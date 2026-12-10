#pragma once

#include <vector>
#include <cmath>
#include <cfloat>
#include <map>
#include <queue>
#include "GameLogic/AI.h"
#include "GameLogic/AIPathfind.h"
#include "GameLogic/GameLogic.h"
#include "GameLogic/TerrainLogic.h"
#include "GameLogic/Object.h"
#include "GameLogic/Module/ContainModule.h"

namespace RallyPath
{
struct Footprint
{
	Coord3D center;
	Real c, s, rx, ry;

	explicit Footprint(Object *obj, Real padding = 3.0f) : center(*obj->getPosition()),
		c((Real)Cos(obj->getOrientation())), s((Real)Sin(obj->getOrientation()))
	{
		const GeometryInfo &g = obj->getGeometryInfo();
		rx = g.getMajorRadius() + padding;
		ry = (g.getGeomType() == GEOMETRY_BOX ? g.getMinorRadius() : g.getMajorRadius()) + padding;
	}
	Coord3D local(const Coord3D &p) const
	{
		Coord3D result = {(p.x - center.x) * c + (p.y - center.y) * s,
			-(p.x - center.x) * s + (p.y - center.y) * c, 0};
		return result;
	}
	Coord3D world(Real x, Real y) const
	{
		Coord3D result = {center.x + x * c - y * s, center.y + x * s + y * c, center.z};
		return result;
	}
	Bool contains(const Coord3D &p) const
	{
		const Coord3D q = local(p);
		return fabsf(q.x) < rx - 0.05f && fabsf(q.y) < ry - 0.05f;
	}
	Coord3D corridorExit(const Coord3D &inside, const Coord3D &outside) const
	{
		const Coord3D a = local(inside), b = local(outside);
		const Real from[] = {a.x, a.y}, delta[] = {b.x - a.x, b.y - a.y};
		const Real extent[] = {rx, ry};
		Real first = -FLT_MAX, last = FLT_MAX;
		Bool intersects = TRUE;
		for (Int axis = 0; axis < 2; ++axis)
		{
			if (fabsf(delta[axis]) < 0.00001f)
			{
				intersects = intersects && fabsf(from[axis]) <= extent[axis];
			}
			else
			{
				const Real t1 = (-extent[axis] - from[axis]) / delta[axis];
				const Real t2 = (extent[axis] - from[axis]) / delta[axis];
				first = __max(first, __min(t1, t2));
				last = __min(last, __max(t1, t2));
			}
		}
		if (intersects && last >= first && last != FLT_MAX)
		{
			return world(__max(-rx, __min(rx, a.x + delta[0] * last)),
				__max(-ry, __min(ry, a.y + delta[1] * last)));
		}
		// Exit bones outside the footprint still attach to its nearest edge.
		Real x = __max(-rx, __min(rx, a.x)), y = __max(-ry, __min(ry, a.y));
		if (rx - fabsf(x) <= ry - fabsf(y))
		{
			x = x < 0.0f ? -rx : rx;
		}
		else
		{
			y = y < 0.0f ? -ry : ry;
		}
		return world(x, y);
	}
	Bool crosses(const Coord3D &a, const Coord3D &b) const
	{
		const Coord3D p = local(a), q = local(b);
		const Real from[] = {p.x, p.y}, delta[] = {q.x - p.x, q.y - p.y};
		const Real extent[] = {rx - 0.05f, ry - 0.05f};
		Real first = 0.0f, last = 1.0f;
		for (Int axis = 0; axis < 2; ++axis)
		{
			if (fabsf(delta[axis]) < 0.00001f)
			{
				if (fabsf(from[axis]) >= extent[axis])
				{
					return FALSE;
				}
			}
			else
			{
				const Real t1 = (-extent[axis] - from[axis]) / delta[axis];
				const Real t2 = (extent[axis] - from[axis]) / delta[axis];
				first = __max(first, __min(t1, t2));
				last = __min(last, __max(t1, t2));
				if (first >= last)
				{
					return FALSE;
				}
			}
		}
		return last > first;
	}
};

inline Real distance(const Coord3D &a, const Coord3D &b)
{
 const Real dx = a.x - b.x, dy = a.y - b.y;
 return sqrtf(dx * dx + dy * dy);
}

struct RouteNode
{
 Int x, y, layer, parent;
 Real cost, offset;
 RouteNode() : x(0), y(0), layer(0), parent(-1), cost(FLT_MAX), offset(0.5f) {}
 Coord3D position() const
 {
  Coord3D p = {(x + offset) * PATHFIND_CELL_SIZE, (y + offset) * PATHFIND_CELL_SIZE, 0};
  p.z = TheTerrainLogic->getLayerHeight(p.x, p.y, (PathfindLayerEnum)layer);
  return p;
 }
};

struct Candidate
{
 Int key;
 Real score, cost;
 Candidate(Int k, Real s, Real c) : key(k), score(s), cost(c) {}
 Bool operator<(const Candidate &other) const
 {
  return score > other.score || (score == other.score && key > other.key);
 }
};

class GroundRoute
{
 Pathfinder *finder;
 Int width, height, diameter;
 Bool staticOnly;
public:
 explicit GroundRoute(Int d, Bool staticObstaclesOnly = FALSE) : finder(TheAI->pathfinder()), width(finder->getExtent()->x + 1), height(finder->getExtent()->y + 1), diameter(d), staticOnly(staticObstaclesOnly) {}
 Int key(Int x, Int y, Int layer) const
 {
  return (layer * height + y) * width + x;
 }
 Bool clear(Int x, Int y, Int layer) const
 {
  if (x < 0 || y < 0 || x >= width || y >= height || (layer > LAYER_GROUND && !finder->isPathfindLayerPassable((PathfindLayerEnum)layer)))
  {
   return FALSE;
  }
  PathfindCell *cell = finder->getCell((PathfindLayerEnum)layer, x, y);
  if (staticOnly)
  {
   const Int radius = diameter / 2, above = __max(1, radius);
   for (Int dx = -radius; dx < above; ++dx)
   {
    for (Int dy = -radius; dy < above; ++dy)
    {
     if (radius > 1 && (dx == -radius || dx == above - 1) && (dy == -radius || dy == above - 1))
     {
      continue;
     }
     PathfindCell *part = finder->getCell((PathfindLayerEnum)layer, x + dx, y + dy);
     if (!part || part->getType() != PathfindCell::CELL_CLEAR)
     {
      return FALSE;
     }
    }
   }
   return cell && cell->getType() == PathfindCell::CELL_CLEAR;
  }
  return cell && cell->getType() == PathfindCell::CELL_CLEAR &&
   finder->clearCellForDiameter(FALSE, x, y, (PathfindLayerEnum)layer, diameter) == diameter;
 }
 Bool visible(const Coord3D &a, const Coord3D &b, Int layer) const
 {
  const Int steps = __max(1, (Int)(distance(a, b) / (PATHFIND_CELL_SIZE * 0.35f)));
  Int px = (Int)floorf(a.x / PATHFIND_CELL_SIZE), py = (Int)floorf(a.y / PATHFIND_CELL_SIZE);
  for (Int i = 0; i <= steps; ++i)
  {
   const Real t = (Real)i / steps;
   const Int x = (Int)floorf((a.x + (b.x - a.x) * t) / PATHFIND_CELL_SIZE);
   const Int y = (Int)floorf((a.y + (b.y - a.y) * t) / PATHFIND_CELL_SIZE);
   if (!clear(x, y, layer) || (x != px && y != py && (!clear(px, y, layer) || !clear(x, py, layer))))
   {
    return FALSE;
   }
   px = x;
   py = y;
  }
  return TRUE;
 }
 Bool anchor(const Coord3D &p, RouteNode &out) const
 {
  out.x = (Int)floorf(p.x / PATHFIND_CELL_SIZE);
  out.y = (Int)floorf(p.y / PATHFIND_CELL_SIZE);
  out.layer = TheTerrainLogic->getLayerForDestination(&p);
  out.offset = diameter % 2 ? 0.5f : 0.0f;
  if (clear(out.x, out.y, out.layer))
  {
   return TRUE;
  }
  const Int cx = out.x, cy = out.y;
  Real best = FLT_MAX;
  for (Int y = cy - 4; y <= cy + 4; ++y)
  {
   for (Int x = cx - 4; x <= cx + 4; ++x)
   {
    RouteNode n;
    n.x = x; n.y = y; n.layer = out.layer; n.offset = out.offset;
    const Real d = distance(p, n.position());
    if (clear(x, y, out.layer) && d < best)
    {
     best = d; out.x = x; out.y = y;
    }
   }
  }
  return best < FLT_MAX;
 }
 Bool build(const Coord3D &start, const Coord3D &end, std::vector<Coord3D> &path) const
 {
  RouteNode first, last;
  if (!anchor(start, first) || !anchor(end, last))
  {
   return FALSE;
  }
  if (first.layer == last.layer && visible(start, end, first.layer))
  {
   path.push_back(start); path.push_back(end);
   return TRUE;
  }
  std::map<Int, RouteNode> nodes;
  std::priority_queue<Candidate> open;
  const Int begin = key(first.x, first.y, first.layer), finish = key(last.x, last.y, last.layer);
  first.cost = 0;
  nodes[begin] = first;
  open.push(Candidate(begin, distance(start, end), 0));
  Bool found = FALSE;
  for (Int expanded = 0; !open.empty() && expanded < 16000;)
  {
   const Candidate candidate = open.top(); open.pop();
   const RouteNode current = nodes[candidate.key];
   if (candidate.cost != current.cost)
   {
    continue;
   }
   if (candidate.key == finish)
   {
    found = TRUE;
    break;
   }
   ++expanded;
   PathfindCell *cell = finder->getCell((PathfindLayerEnum)current.layer, current.x, current.y);
   for (Int step = 0; step < 9; ++step)
   {
    static const Int dx[] = {-1, 0, 1, -1, 1, -1, 0, 1, 0};
    static const Int dy[] = {-1, -1, -1, 0, 0, 1, 1, 1, 0};
    RouteNode next;
    next.offset = current.offset;
    next.x = current.x + dx[step]; next.y = current.y + dy[step];
    next.layer = step == 8 ? cell->getConnectLayer() : current.layer;
    if (next.layer == LAYER_INVALID || (step == 8 && next.layer == current.layer) || !clear(next.x, next.y, next.layer))
    {
     continue;
    }
    if (step < 8 && dx[step] && dy[step] && (!clear(next.x, current.y, next.layer) || !clear(current.x, next.y, next.layer)))
    {
     continue;
    }
    const Int nextKey = key(next.x, next.y, next.layer);
    Real cost = current.cost + (step == 8 ? 1.0f : (dx[step] && dy[step] ? 14.142136f : 10.0f));
    Int parent = candidate.key;
    if (staticOnly && current.parent >= 0 && step < 8)
    {
     const RouteNode &ancestor = nodes[current.parent];
     if (ancestor.layer == next.layer && visible(ancestor.position(), next.position(), next.layer))
     {
      const Real shortcut = ancestor.cost + distance(ancestor.position(), next.position());
      if (shortcut < cost)
      {
       cost = shortcut;
       parent = current.parent;
      }
     }
    }
    if (nodes.find(nextKey) == nodes.end() || cost < nodes[nextKey].cost)
    {
     next.cost = cost; next.parent = parent;
     nodes[nextKey] = next;
     open.push(Candidate(nextKey, cost + distance(next.position(), end), cost));
    }
   }
  }
  if (!found)
  {
   return FALSE;
  }
  std::vector<RouteNode> route;
  for (Int k = finish; k >= 0; k = nodes[k].parent)
  {
   route.insert(route.begin(), nodes[k]);
  }
  path.push_back(start);
  if (!visible(start, route[0].position(), first.layer))
  {
   path.push_back(route[0].position());
  }
  for (size_t i = 0; i + 1 < route.size();)
  {
   size_t j = i + 1;
   for (size_t k = i + 1; k < route.size() && route[k].layer == route[i].layer; ++k)
   {
    if (visible(path.back(), route[k].position(), route[i].layer))
    {
     j = k;
    }
   }
   path.push_back(route[j].position());
   i = j;
  }
  if (path.size() > 1 && visible(path[path.size() - 2], end, last.layer))
  {
   path.back() = end;
  }
  else
  {
   path.push_back(end);
  }
  if (staticOnly && first.layer == last.layer)
  {
   for (size_t i = 0; i + 2 < path.size(); ++i)
   {
    for (size_t j = path.size() - 1; j > i + 1; --j)
    {
     if (visible(path[i], path[j], first.layer))
     {
      path.erase(path.begin() + i + 1, path.begin() + j);
      break;
     }
    }
   }
  }
  return TRUE;
 }
};


inline Int unitDiameter(Real radius)
{
	Real size = 2.0f * radius;
	if (size > 10.0f && size < 20.0f)
	{
		size = 20.0f;
	}
	Int diameter = __max(1, __min(4, (Int)(size / PATHFIND_CELL_SIZE + 0.3f)));
	return diameter > 1 ? diameter / 2 * 2 : diameter;
}

inline Bool hasSideEntries(Object *target)
{
	return target && target->isKindOf(KINDOF_STRUCTURE) && target->getContain() &&
		target->getContain()->isTunnelContain();
}

inline Bool tunnelEntry(Object *target, const Coord3D &origin, Int diameter,
	Coord3D &door, Coord3D &approach, std::vector<Coord3D> &path, Bool staticObstaclesOnly = FALSE)
{
	path.clear();
	if (!hasSideEntries(target))
	{
		return FALSE;
	}
	const Footprint box(target, 0.0f);
	const Coord3D localOrigin = box.local(origin);
	const Real gap = diameter * PATHFIND_CELL_SIZE * 0.5f + PATHFIND_CELL_SIZE;
	GroundRoute finder(diameter, staticObstaclesOnly);
	Real best = FLT_MAX;
	for (Int side = 0; side < 4; ++side)
	{
		const Real nx = side == 0 ? 1.0f : (side == 2 ? -1.0f : 0.0f);
		const Real ny = side == 1 ? 1.0f : (side == 3 ? -1.0f : 0.0f);
		const Real margin = PATHFIND_CELL_SIZE * 0.5f;
		const Real x = nx != 0.0f ? nx * box.rx : __max(-box.rx + margin, __min(box.rx - margin, localOrigin.x));
		const Real y = ny != 0.0f ? ny * box.ry : __max(-box.ry + margin, __min(box.ry - margin, localOrigin.y));
		Coord3D entry = box.world(x, y);
		Coord3D outside = box.world(x + nx * gap, y + ny * gap);
		entry.z = TheTerrainLogic->getGroundHeight(entry.x, entry.y);
		outside.z = TheTerrainLogic->getGroundHeight(outside.x, outside.y);
		const Int layer = TheTerrainLogic->getLayerForDestination(&outside);
		const Int cellX = (Int)floorf(outside.x / PATHFIND_CELL_SIZE);
		const Int cellY = (Int)floorf(outside.y / PATHFIND_CELL_SIZE);
		if (!finder.clear(cellX, cellY, layer))
		{
			continue;
		}
		if (distance(origin, outside) + gap >= best)
		{
			continue;
		}
		Bool blocked = FALSE;
		for (Object *other = TheGameLogic->getFirstObject(); other; other = other->getNextObject())
		{
			if (other != target && !other->isEffectivelyDead() && other->isKindOf(KINDOF_STRUCTURE) &&
				Footprint(other, diameter * PATHFIND_CELL_SIZE * 0.5f).crosses(entry, outside))
			{
				blocked = TRUE;
				break;
			}
		}
		if (blocked)
		{
			continue;
		}
		std::vector<Coord3D> candidate;
		if (!finder.build(origin, outside, candidate))
		{
			continue;
		}
		Real length = gap;
		for (size_t i = 1; i < candidate.size(); ++i)
		{
			length += distance(candidate[i - 1], candidate[i]);
		}
		if (length < best)
		{
			best = length;
			door = entry;
			approach = outside;
			path = candidate;
		}
	}
	return best < FLT_MAX;
}
}
