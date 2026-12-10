#pragma once

#include <vector>
#include <cmath>
#include <cfloat>
#include <map>
#include <queue>
#include "Common/ThingTemplate.h"
#include "GameLogic/Module/ProductionUpdate.h"
#include "GameLogic/AI.h"
#include "GameLogic/RallyPath.h"
#include "GameClient/RallyPreviewFoundation.h"
#include "GameLogic/AIPathfind.h"
#include "GameLogic/GameLogic.h"
#include "GameLogic/TerrainLogic.h"
#include "GameLogic/Object.h"
#include "GameLogic/Module/UpdateModule.h"
#include "GameClient/ControlBar.h"
#include "GameClient/Drawable.h"
#include "Common/DrawModule.h"

namespace RallyPreviewPath
{
const Real outlinePadding = 2.0f;
const Real maxExitPreviewLength = 15.0f;

using RallyPath::Footprint;
using RallyPath::distance;
using RallyPath::GroundRoute;

inline Coord3D entrance(Object *obj, Real padding = 0.0f)
{
	Coord3D start = *obj->getPosition(), end = start;
	ExitInterface *exit = obj->getObjectExitInterface();
	const Bool hasEnd = exit && exit->getNaturalRallyPoint(end, FALSE);
	Bool hasStart = exit && exit->getExitPosition(start);
	if (!hasStart)
	{
		hasStart = obj->getSingleLogicalBonePosition("ExitStart", &start, nullptr) ||
			obj->getSingleLogicalBonePosition("ExitStart01", &start, nullptr);
	}
	if (!hasEnd)
	{
		end = start;
		start = *obj->getPosition();
		if (!hasStart)
		{
			end.x += cosf(obj->getOrientation());
			end.y += sinf(obj->getOrientation());
		}
	}
	const Coord3D &center = *obj->getPosition();
	if (padding == 0.0f && hasStart && hasEnd &&
		fabsf(start.x - center.x) + fabsf(start.y - center.y) < 1.0f &&
		fabsf(end.x - center.x) + fabsf(end.y - center.y) < 1.0f)
	{
		return start;
	}
	if (obj->isKindOf(KINDOF_STRUCTURE) || obj->getGeometryInfo().getGeomType() == GEOMETRY_BOX)
	{
		return Footprint(obj, padding).corridorExit(start, end);
	}
	const Real dx = end.x - center.x, dy = end.y - center.y;
	const Real angle = fabsf(dx) + fabsf(dy) > 0.001f ? atan2f(dy, dx) : obj->getOrientation();
	const Real radius = obj->getGeometryInfo().getBoundingCircleRadius() + padding;
	Coord3D result = {center.x + cosf(angle) * radius, center.y + sinf(angle) * radius, center.z};
	return result;
}

inline Int previewDiameter(Object *source)
{
	const CommandSet *commands = TheControlBar ? TheControlBar->findCommandSet(source->getCommandSetString()) : nullptr;
	Bool infantry = FALSE;
	for (Int i = 0; commands && i < MAX_COMMANDS_PER_SET; ++i)
	{
		const CommandButton *command = commands->getCommandButton(i);
		const ThingTemplate *unit = command && command->getCommandType() == GUI_COMMAND_UNIT_BUILD ? command->getThingTemplate() : nullptr;
		if (!unit || unit->isKindOf(KINDOF_AIRCRAFT))
		{
			continue;
		}
		if (!unit->isKindOf(KINDOF_INFANTRY))
		{
			return 2;
		}
		infantry = TRUE;
	}
	return infantry || source->isKindOf(KINDOF_FS_BARRACKS) ? 1 : 2;
}

struct Corridor
{
	Coord3D door, approach;
	Bool ground;

 explicit Corridor(Object *obj) : door(entrance(obj)), approach(door), ground(TRUE)
 {
  Coord3D inside = *obj->getPosition(), outside = inside;
  ExitInterface *exit = obj->getObjectExitInterface();
  Bool hasStart = exit && exit->getExitPosition(inside);
  Bool hasEnd = exit && exit->getNaturalRallyPoint(outside, FALSE);
  if (!hasStart)
  {
   hasStart = obj->getSingleLogicalBonePosition("ExitStart", &inside, nullptr) ||
    obj->getSingleLogicalBonePosition("ExitStart01", &inside, nullptr);
  }
  if (!hasEnd)
  {
   hasEnd = obj->getSingleLogicalBonePosition("ExitEnd", &outside, nullptr) ||
    obj->getSingleLogicalBonePosition("ExitEnd01", &outside, nullptr);
  }
  Real dx = outside.x - inside.x, dy = outside.y - inside.y;
  Real length = sqrtf(dx * dx + dy * dy);
  if (hasStart && hasEnd && length < 1.0f)
  {
   door = approach = inside;
   ground = FALSE;
   return;
  }
  if (length < 1.0f)
  {
   dx = cosf(obj->getOrientation()); dy = sinf(obj->getOrientation());
   outside.x = inside.x + dx; outside.y = inside.y + dy;
   length = 1.0f;
  }
  door = Footprint(obj, 0).corridorExit(inside, outside);
  const GroundRoute finder(previewDiameter(obj), TRUE);
  approach = door;
  Coord3D natural;
  if (exit && exit->getNaturalRallyPoint(natural, TRUE))
  {
   const Real gap = distance(door, natural);
   if (gap > maxExitPreviewLength)
   {
    const Real scale = maxExitPreviewLength / gap;
    natural.x = door.x + (natural.x - door.x) * scale;
    natural.y = door.y + (natural.y - door.y) * scale;
   }
   const Int layer = TheTerrainLogic->getLayerForDestination(&natural);
   if (finder.clear((Int)floorf(natural.x / PATHFIND_CELL_SIZE),
    (Int)floorf(natural.y / PATHFIND_CELL_SIZE), layer))
   {
    approach = natural;
    return;
   }
  }
  for (Real gap = 5.0f; gap <= maxExitPreviewLength; gap += 5.0f)
  {
   approach.x = door.x + dx / length * gap;
   approach.y = door.y + dy / length * gap;
   const Int layer = TheTerrainLogic->getLayerForDestination(&approach);
   if (finder.clear((Int)floorf(approach.x / PATHFIND_CELL_SIZE),
    (Int)floorf(approach.y / PATHFIND_CELL_SIZE), layer))
   {
    break;
   }
  }
 }
};

inline void brackets(Object *obj, Int corner, std::vector<Coord3D> &path)
{
	path.clear();
	const Footprint box(obj, outlinePadding);
	const Real sx = corner == 0 || corner == 3 ? 1.0f : -1.0f;
	const Real sy = corner < 2 ? 1.0f : -1.0f;
	const Real radius = __min(8.0f, __min(box.rx, box.ry) * 0.3f);
	const Real arm = __min(8.0f, __min(box.rx, box.ry) * 0.22f);
	path.push_back(box.world(sx * (box.rx - radius - arm), sy * box.ry));
	for (Int i = 0; i <= 12; ++i)
	{
		const Real angle = 1.570796327f * i / 12;
		path.push_back(box.world(sx * (box.rx - radius + radius * sinf(angle)),
			sy * (box.ry - radius + radius * cosf(angle))));
	}
	path.push_back(box.world(sx * box.rx, sy * (box.ry - radius - arm)));
}

struct CachedRoute
{
 Coord3D start, end, targetDoor;
 ObjectID targetID;
 Real targetAngle;
 UnsignedInt frame;
 Bool valid;
 Int diameter;
 std::vector<Coord3D> points;
 CachedRoute() : targetID(INVALID_ID), targetAngle(0), frame(0), valid(FALSE), diameter(0) { start.zero(); end.zero(); }
};

inline void alignSourceClearance(Object *source, const Corridor &exit, std::vector<Coord3D> &path)
{
 if (!exit.ground || path.size() < 2)
 {
  return;
 }
 const Footprint base(source, 0.0f);
 const Coord3D local = base.local(exit.approach);
 const Real gap = __min(maxExitPreviewLength, __max(fabsf(local.x) - base.rx, fabsf(local.y) - base.ry));
 if (gap < 2.0f)
 {
  return;
 }
 const Footprint border(source, gap);
 const GroundRoute finder(previewDiameter(source), TRUE);
 const Int layer = TheTerrainLogic->getLayerForDestination(&exit.approach);
 Coord3D nodes[5] = {exit.approach, border.world(-border.rx, -border.ry),
  border.world(border.rx, -border.ry), border.world(border.rx, border.ry), border.world(-border.rx, border.ry)};
 Real costs[5] = {0.0f, FLT_MAX, FLT_MAX, FLT_MAX, FLT_MAX};
 Int parents[5] = {-1, -1, -1, -1, -1};
 Bool visited[5] = {FALSE, FALSE, FALSE, FALSE, FALSE};
 for (Int pass = 0; pass < 5; ++pass)
 {
  Int nearest = -1;
  for (Int i = 0; i < 5; ++i)
  {
   if (!visited[i] && costs[i] < FLT_MAX && (nearest < 0 || costs[i] < costs[nearest]))
   {
    nearest = i;
   }
  }
  if (nearest < 0)
  {
   break;
  }
  visited[nearest] = TRUE;
  for (Int i = 1; i < 5; ++i)
  {
   const Real cost = costs[nearest] + distance(nodes[nearest], nodes[i]);
   if (!visited[i] && cost < costs[i] && !border.crosses(nodes[nearest], nodes[i]) &&
    TheTerrainLogic->getLayerForDestination(&nodes[i]) == layer && finder.visible(nodes[nearest], nodes[i], layer))
   {
    costs[i] = cost;
    parents[i] = nearest;
   }
  }
 }
 Real best = FLT_MAX, suffix = 0.0f;
 Int bestNode = -1;
 size_t bestJoin = 0;
 Bool suffixClear = TRUE;
 for (size_t k = path.size() - 1; k > 0; --k)
 {
  if (k + 1 < path.size())
  {
   suffix += distance(path[k], path[k + 1]);
   suffixClear = suffixClear && !border.crosses(path[k], path[k + 1]);
  }
  if (!suffixClear || border.contains(path[k]) || TheTerrainLogic->getLayerForDestination(&path[k]) != layer)
  {
   continue;
  }
  for (Int i = 0; i < 5; ++i)
  {
   const Real cost = costs[i] + distance(nodes[i], path[k]) + suffix;
   if (cost < best && !border.crosses(nodes[i], path[k]) && finder.visible(nodes[i], path[k], layer))
   {
    best = cost;
    bestNode = i;
    bestJoin = k;
   }
  }
 }
 if (bestNode >= 0)
 {
  std::vector<Coord3D> aligned;
  for (Int i = bestNode; i >= 0; i = parents[i])
  {
   aligned.insert(aligned.begin(), nodes[i]);
  }
  for (size_t k = bestJoin; k < path.size(); ++k)
  {
   if (distance(aligned.back(), path[k]) > 0.05f)
   {
    aligned.push_back(path[k]);
   }
  }
  path.swap(aligned);
 }
}

inline Coord3D doorwayContact(Object *source, const Coord3D &start, const Coord3D &outside, const Coord3D &door)
{
	Drawable *draw = source->getDrawable();
	const Real length = distance(start, outside);
	if (!draw || !source->isKindOf(KINDOF_STRUCTURE) || length < 0.05f)
	{
		return door;
	}
	const Real dx = (outside.x - start.x) / length, dy = (outside.y - start.y) / length;
	Coord3D origin = {start.x, start.y, source->getPosition()->z};
	Real edge = -FLT_MAX;
	for (DrawModule **module = draw->getDrawModules(); *module; ++module)
	{
		ObjectDrawInterface *part = (*module)->getObjectDrawInterface();
		Real hit;
		if (part && part->getRallyFoundationContact(origin, dx, dy, hit))
		{
			edge = __max(edge, hit);
		}
	}
	if (edge == -FLT_MAX)
	{
		return start;
	}
	// Tuck the line under the threshold so its end cap stays in contact at different zoom levels.
	Coord3D contact = {origin.x + dx * (edge - 0.5f), origin.y + dy * (edge - 0.5f), door.z};
	return contact;
}

inline void build(Object *source, const Coord3D &destination, Object *target, std::vector<Coord3D> &path)
{
	path.clear();
	ExitInterface *exit = source ? source->getObjectExitInterface() : nullptr;
	Coord3D start, natural;
	if (!exit || !exit->getNaturalRallyPoint(natural, FALSE))
	{
		return;
	}
	if (!exit->getExitPosition(start))
	{
		start = *source->getPosition();
	}
	const Bool structure = source->isKindOf(KINDOF_STRUCTURE);
	if (distance(start, natural) < 0.05f && !structure)
	{
		path.push_back(doorwayContact(source, start, destination, start));
		path.push_back(destination);
		return;
	}
	if (distance(start, natural) < 0.05f)
	{
		natural = destination;
		if (distance(start, natural) < 0.05f)
		{
			natural.x += cosf(source->getOrientation());
			natural.y += sinf(source->getOrientation());
		}
	}
	const Footprint base = structure ? routingBorder(source) : Footprint(source, 0.0f);
	const Coord3D door = base.corridorExit(start, natural);
	const Coord3D contact = doorwayContact(source, start, natural, Footprint(source, 0.0f).corridorExit(start, natural));
	path.push_back(contact);
	if (structure && distance(contact, door) > 0.05f)
	{
		path.push_back(door);
	}
	Coord3D end = destination;
	if (structure && base.contains(end))
	{
		end = base.corridorExit(end, end);
	}
	if (!base.crosses(door, end) || base.contains(end))
	{
		if (distance(path.back(), end) > 0.05f)
		{
			path.push_back(end);
		}
		return;
	}

	// Use only corners that the building actually hides from its doorway.
	Coord3D nodes[6] = {door, base.world(-base.rx, -base.ry), base.world(base.rx, -base.ry),
		base.world(base.rx, base.ry), base.world(-base.rx, base.ry), end};
	Real costs[6] = {0.0f, FLT_MAX, FLT_MAX, FLT_MAX, FLT_MAX, FLT_MAX};
	Int parents[6] = {-1, -1, -1, -1, -1, -1};
	Bool visited[6] = {FALSE, FALSE, FALSE, FALSE, FALSE, FALSE};
	for (Int pass = 0; pass < 6; ++pass)
	{
		Int nearest = -1;
		for (Int i = 0; i < 6; ++i)
		{
			if (!visited[i] && costs[i] < FLT_MAX && (nearest < 0 || costs[i] < costs[nearest]))
			{
				nearest = i;
			}
		}
		if (nearest < 0 || nearest == 5)
		{
			break;
		}
		visited[nearest] = TRUE;
		for (Int i = 1; i < 6; ++i)
		{
			const Real cost = costs[nearest] + distance(nodes[nearest], nodes[i]);
			if (!visited[i] && cost < costs[i] && !base.crosses(nodes[nearest], nodes[i]))
			{
				costs[i] = cost;
				parents[i] = nearest;
			}
		}
	}
	std::vector<Coord3D> suffix;
	for (Int i = 5; i > 0; i = parents[i])
	{
		if (parents[i] < 0 || distance(nodes[i], nodes[parents[i]]) > 0.05f)
		{
			suffix.insert(suffix.begin(), nodes[i]);
		}
	}
	for (size_t i = 0; i < suffix.size(); ++i)
	{
		if (!structure || i + 1 == suffix.size())
		{
			path.push_back(suffix[i]);
			continue;
		}
		const Coord3D before = path.back(), corner = suffix[i], after = suffix[i + 1];
		const Real inLength = distance(before, corner), outLength = distance(corner, after);
		const Real trim = __min(SelectionFoundation::outlineClearance + SelectionFoundation::rallyClearance,
			0.5f * __min(inLength, outLength));
		if (trim <= 0.05f)
		{
			path.push_back(corner);
			continue;
		}
		for (Int sample = 0; sample <= 6; ++sample)
		{
			const Real t = sample / 6.0f;
			const Real entry = (1.0f - t) * (1.0f - t) * trim / inLength, leave = t * t * trim / outLength;
			Coord3D point = {corner.x + (before.x - corner.x) * entry + (after.x - corner.x) * leave,
				corner.y + (before.y - corner.y) * entry + (after.y - corner.y) * leave, corner.z};
			path.push_back(point);
		}
	}
}

}
