#pragma once

#include <algorithm>
#include "GameClient/RallyPreviewPath.h"

namespace RallyPreviewPath
{
const Real sharedLaneSpacing = 15.0f;
struct Route
{
 Object *source, *target;
 std::vector<Coord3D> points;
 Route(Object *s, Object *t) : source(s), target(t) {}
 Bool operator<(const Route &other) const { return source->getID() < other.source->getID(); }
};

inline Real length(const std::vector<Coord3D> &path)
{
 Real result = 0;
 for (size_t i = 1; i < path.size(); ++i)
 {
  result += distance(path[i - 1], path[i]);
 }
 return result;
}

inline Coord3D interpolate(const Coord3D &a, const Coord3D &b, Real t)
{
 Coord3D p = {a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t, a.z + (b.z - a.z) * t};
 return p;
}

inline Real projection(const Coord3D &p, const Coord3D &a, const Coord3D &b)
{
 const Real dx = b.x - a.x, dy = b.y - a.y;
 const Real divisor = dx * dx + dy * dy;
 return divisor > 0.001f ? __max(0.0f, __min(1.0f, ((p.x - a.x) * dx + (p.y - a.y) * dy) / divisor)) : 0.0f;
}

inline Bool intersection(const Coord3D &a, const Coord3D &b, const Coord3D &c, const Coord3D &d, Real &t)
{
 const Real dx = b.x - a.x, dy = b.y - a.y, ex = d.x - c.x, ey = d.y - c.y;
 const Real divisor = dx * ey - dy * ex;
 if (fabsf(divisor) < 0.001f)
 {
  return FALSE;
 }
 t = ((c.x - a.x) * ey - (c.y - a.y) * ex) / divisor;
 const Real u = ((c.x - a.x) * dy - (c.y - a.y) * dx) / divisor;
 return t > 0.001f && t < 0.999f && u > 0.001f && u < 0.999f;
}

inline Bool sameDestination(const Route &a, const Route &b)
{
 return a.source->getControllingPlayer() == b.source->getControllingPlayer() &&
  a.target == b.target && !a.points.empty() && !b.points.empty() && distance(a.points.back(), b.points.back()) < 0.1f;
}

struct Network
{
 std::vector<Route> routes, strokes;
};

inline void appendUnique(std::vector<Coord3D> &points, const Coord3D &p)
{
 if (points.empty() || distance(points.back(), p) > 0.05f)
 {
  points.push_back(p);
 }
}

inline void alignDestinationApproach(Route &route, const std::vector<Route> &routes)
{
 if (!route.target || route.points.size() < 3)
 {
  return;
 }
 const Coord3D &end = route.points.back(), &entry = route.points[route.points.size() - 2];
 const Real entryLength = distance(entry, end);
 Real approachLength = 100.0f;
 Int count = 0;
 for (size_t i = 0; i < routes.size(); ++i)
 {
  if (sameDestination(route, routes[i]))
  {
   ++count;
   approachLength = __min(approachLength, length(routes[i].points) * 0.25f);
  }
 }
 if (count < 2 || entryLength < 0.1f || approachLength < 40.0f)
 {
  return;
 }
 const Coord3D merge = interpolate(end, entry, approachLength / entryLength);
 const GroundRoute finder(previewDiameter(route.source), TRUE);
 const Int layer = TheTerrainLogic->getLayerForDestination(&entry);
 if (TheTerrainLogic->getLayerForDestination(&merge) != layer || !finder.visible(merge, entry, layer))
 {
  return;
 }
 Real prefix = 0.0f, best = length(route.points) * 1.15f + 10.0f;
 std::vector<Coord3D> aligned;
 for (size_t i = 1; i + 1 < route.points.size(); ++i)
 {
  const Coord3D &a = route.points[i - 1], &b = route.points[i];
  const Real segment = distance(a, b);
  const Real t = projection(merge, a, b);
  const Coord3D p = interpolate(a, b, t);
  const Real cost = prefix + segment * t + distance(p, merge) + approachLength;
  if (prefix + segment * t >= 25.0f && cost < best &&
   (p.x - merge.x) * (end.x - entry.x) + (p.y - merge.y) * (end.y - entry.y) <= 0.01f &&
   TheTerrainLogic->getLayerForDestination(&p) == layer && finder.visible(p, merge, layer))
  {
   aligned.assign(route.points.begin(), route.points.begin() + i);
   appendUnique(aligned, p);
   appendUnique(aligned, merge);
   appendUnique(aligned, entry);
   appendUnique(aligned, end);
   best = cost;
  }
  prefix += segment;
 }
 if (!aligned.empty())
 {
  route.points.swap(aligned);
 }
}

inline Bool laneBefore(const Route &a, const Route &b)
{
 const Coord3D &end = a.points.back(), &prev = a.points[a.points.size() - 2];
 const Coord3D &pa = *a.source->getPosition(), &pb = *b.source->getPosition();
 const Real side = -(end.y - prev.y) * (pa.x - pb.x) + (end.x - prev.x) * (pa.y - pb.y);
 return fabsf(side) > 0.01f ? side < 0.0f : a.source->getID() < b.source->getID();
}

inline void joinRoute(Route &branch, const std::vector<Route> &earlier, Route &stroke)
{
 const std::vector<Coord3D> original = branch.points;
 const Real originalLength = length(original);
 const GroundRoute finder(previewDiameter(branch.source), TRUE);
 Real bestShared = 5.0f, bestLength = FLT_MAX;
 std::vector<Coord3D> bestPath, bestStem;
 for (size_t r = 0; r < earlier.size(); ++r)
 {
  const Route &trunk = earlier[r];
  if (!sameDestination(branch, trunk))
  {
   continue;
  }
  Real prefix = 0;
  for (size_t i = 1; i < original.size(); ++i)
  {
   const Coord3D &a = original[i - 1], &b = original[i];
   const Real segmentLength = distance(a, b);
   Real suffix = length(trunk.points);
   for (size_t j = 1; j < trunk.points.size(); ++j)
   {
    const Coord3D &c = trunk.points[j - 1], &d = trunk.points[j];
    const Real trunkLength = distance(c, d);
    const Int samples = __max(1, __min(128, (Int)(segmentLength / 20.0f)));
    Real crossing = 0;
    const Bool crosses = intersection(a, b, c, d, crossing);
    for (Int sample = 0; sample <= samples + (crosses ? 1 : 0); ++sample)
    {
     const Real t = sample > samples ? crossing : (Real)sample / samples;
     const Coord3D p = interpolate(a, b, t);
     const Real nearest = projection(p, c, d);
     const Real gap = distance(p, interpolate(c, d, nearest));
     const Real u = __min(1.0f, nearest + (gap > 0.1f && trunkLength > 0.1f ? gap * 2.0f / trunkLength : 0.0f));
     const Coord3D q = interpolate(c, d, u);
     const Real connector = distance(p, q), shared = suffix - trunkLength * u;
     const Real total = prefix + segmentLength * t + connector + shared;
     if (connector > 0.1f && trunkLength > 0.1f && segmentLength > 0.1f &&
      (((q.x - p.x) * (d.x - c.x) + (q.y - p.y) * (d.y - c.y)) < connector * trunkLength * 0.7f ||
       ((q.x - p.x) * (b.x - a.x) + (q.y - p.y) * (b.y - a.y)) < connector * segmentLength * 0.7f))
     {
      continue;
     }
     if (connector > 60.0f || shared < bestShared || total > originalLength * 1.05f + 0.1f ||
      (shared == bestShared && total >= bestLength) || prefix + segmentLength * t < 25.0f)
     {
      continue;
     }
     const Int layer = TheTerrainLogic->getLayerForDestination(&p);
     if (TheTerrainLogic->getLayerForDestination(&q) != layer || fabsf(p.z - q.z) > 8.0f ||
      !finder.visible(p, q, layer))
     {
      continue;
     }
     bestStem.assign(original.begin(), original.begin() + i);
     appendUnique(bestStem, p);
     appendUnique(bestStem, q);
     bestPath = bestStem;
     for (size_t k = j; k < trunk.points.size(); ++k)
     {
      appendUnique(bestPath, trunk.points[k]);
     }
     bestShared = shared;
     bestLength = total;
    }
    suffix -= trunkLength;
   }
   prefix += segmentLength;
  }
 }
 if (!bestPath.empty())
 {
  branch.points = bestPath;
  stroke.points = bestStem;
 }
}

inline void separateCrossings(const Route &route, const std::vector<Route> &earlier, std::vector<Route> &result)
{
 Route part(route.source, route.target);
 for (size_t i = 1; i < route.points.size(); ++i)
 {
  const Coord3D &a = route.points[i - 1], &b = route.points[i];
  const Real segmentLength = distance(a, b);
  if (segmentLength < 0.1f)
  {
   continue;
  }
  std::vector<Real> cuts;
  for (size_t r = 0; r < earlier.size(); ++r)
  {
   if (sameDestination(route, earlier[r]))
   {
    continue;
   }
   for (size_t j = 1; j < earlier[r].points.size(); ++j)
   {
    Real t;
    if (intersection(a, b, earlier[r].points[j - 1], earlier[r].points[j], t))
    {
     const Coord3D p = interpolate(a, b, t);
     const Real u = projection(p, earlier[r].points[j - 1], earlier[r].points[j]);
     if (fabsf(p.z - interpolate(earlier[r].points[j - 1], earlier[r].points[j], u).z) < 8.0f)
     {
      cuts.push_back(t);
     }
    }
   }
  }
  std::sort(cuts.begin(), cuts.end());
  appendUnique(part.points, a);
  Real resume = 0;
  for (size_t k = 0; k < cuts.size(); ++k)
  {
   const Real begin = __max(0.0f, cuts[k] - 7.0f / segmentLength);
   const Real end = __min(1.0f, cuts[k] + 7.0f / segmentLength);
   if (begin > resume)
   {
    appendUnique(part.points, interpolate(a, b, begin));
   }
   if (part.points.size() > 1)
   {
    result.push_back(part);
   }
   resume = __max(resume, end);
   part.points.clear();
   part.points.push_back(interpolate(a, b, resume));
  }
  appendUnique(part.points, b);
 }
 if (part.points.size() > 1)
 {
  result.push_back(part);
 }
}

inline void softenCorners(Route &stroke, const std::vector<Route> &strokes)
{
 if (stroke.points.size() < 3)
 {
  return;
 }
 const GroundRoute finder(previewDiameter(stroke.source), TRUE);
 std::vector<Coord3D> points;
 points.push_back(stroke.points.front());
 for (size_t i = 1; i + 1 < stroke.points.size(); ++i)
 {
  const Coord3D &a = stroke.points[i - 1], &b = stroke.points[i], &c = stroke.points[i + 1];
  const Real incoming = distance(a, b), outgoing = distance(b, c);
  Real radius = __min(12.0f, __min(incoming, outgoing) * 0.3f);
  Bool junction = FALSE;
  for (size_t r = 0; r < strokes.size(); ++r)
  {
   if (strokes[r].source != stroke.source && !strokes[r].points.empty() &&
    distance(strokes[r].points.back(), b) <= radius + 0.1f)
   {
    junction = TRUE;
    break;
   }
  }
  if (junction)
  {
   appendUnique(points, b);
   continue;
  }
  Bool rounded = FALSE;
  const Int layer = TheTerrainLogic->getLayerForDestination(&b);
  while (radius >= 2.0f && !rounded)
  {
   const Coord3D from = interpolate(b, a, radius / incoming), to = interpolate(b, c, radius / outgoing);
   std::vector<Coord3D> arc;
   arc.push_back(from);
   Bool clear = TRUE;
   for (Int n = 1; n <= 8; ++n)
   {
    const Real t = (Real)n / 8;
    const Coord3D p = interpolate(interpolate(from, b, t), interpolate(b, to, t), t);
    clear = clear && TheTerrainLogic->getLayerForDestination(&p) == layer && finder.visible(arc.back(), p, layer);
    arc.push_back(p);
   }
   if (clear)
   {
    for (size_t n = 0; n < arc.size(); ++n)
    {
     appendUnique(points, arc[n]);
    }
    rounded = TRUE;
   }
   radius *= 0.5f;
  }
  if (!rounded)
  {
   appendUnique(points, b);
  }
 }
 appendUnique(points, stroke.points.back());
 stroke.points = points;
}

inline void separateSharedLanes(const std::vector<Route> &routes, std::vector<Route> &strokes)
{
 std::vector<Route> lanes;
 for (size_t r = 0; r < routes.size(); ++r)
 {
  const Route &route = routes[r];
  Route lane = route;
  lane.points.clear();
  std::vector<Coord3D> samples, normals;
  std::vector<Real> offsets;
  Real travelled = 0;
  const Real total = length(route.points);
  Int terminalCount = 0, terminalRank = 0;
  Real terminalLength = 100.0f;
  const Coord3D &end = route.points.back(), &entry = route.points[route.points.size() - 2];
  const Real entryLength = distance(entry, end);
  for (size_t other = 0; other < routes.size(); ++other)
  {
   if (sameDestination(route, routes[other]))
   {
    ++terminalCount;
    terminalRank += laneBefore(routes[other], route) ? 1 : 0;
    const std::vector<Coord3D> &p = routes[other].points;
    Real straight = 0;
    for (size_t k = p.size() - 1; k > 0; --k)
    {
     const Real segment = distance(p[k - 1], p[k]);
     if (segment < 0.01f || (p[k].x - p[k - 1].x) * (end.x - entry.x) +
      (p[k].y - p[k - 1].y) * (end.y - entry.y) < segment * entryLength * 0.999f)
     {
      break;
     }
     straight += segment;
    }
    terminalLength = __min(terminalLength, straight);
   }
  }
  for (size_t i = 1; i < route.points.size(); ++i)
  {
   const Coord3D &a = route.points[i - 1], &b = route.points[i];
   const Real segment = distance(a, b);
   if (segment < 0.01f)
   {
    continue;
   }
   const Int steps = __max(1, (Int)ceilf(segment / 5.0f));
   for (Int j = 0; j <= steps; ++j)
   {
    if (i > 1 && j == 0)
    {
     continue;
    }
    const Real t = (Real)j / steps;
    const Coord3D p = interpolate(a, b, t);
    Int rank = 0, count = 1;
    for (size_t other = 0; other < routes.size(); ++other)
    {
     if (other == r || !sameDestination(route, routes[other]))
     {
      continue;
     }
     const std::vector<Coord3D> &points = routes[other].points;
     for (size_t k = 1; k < points.size(); ++k)
     {
      const Coord3D &c = points[k - 1], &d = points[k];
      const Real size = distance(c, d);
      if (size > 0.01f && (b.x - a.x) * (d.x - c.x) + (b.y - a.y) * (d.y - c.y) > segment * size * 0.98f &&
       distance(p, interpolate(c, d, projection(p, c, d))) < 0.2f)
      {
       ++count;
       if (laneBefore(routes[other], route))
       {
        ++rank;
       }
       break;
      }
     }
    }
    const Real taper = __max(0.0f, __min(1.0f, __min(travelled + segment * t, total - travelled - segment * t) / 12.0f));
    Real offset = (rank - (count - 1) * 0.5f) * sharedLaneSpacing * taper;
    samples.push_back(p);
    Coord3D normal = {-(b.y - a.y) / segment, (b.x - a.x) / segment, 0};
    const Real remaining = total - travelled - segment * t;
    if (terminalCount > 1 && terminalLength >= 40.0f && entryLength > 0.01f && remaining < terminalLength + 60.0f)
    {
     Real blend = __min(1.0f, (terminalLength + 60.0f - remaining) / 60.0f);
     blend = blend * blend * (3.0f - 2.0f * blend);
     offset = (terminalRank - (terminalCount - 1) * 0.5f) * sharedLaneSpacing * taper * blend;
     normal.x = -(end.y - entry.y) / entryLength;
     normal.y = (end.x - entry.x) / entryLength;
    }
    offsets.push_back(offset);
    normals.push_back(normal);
   }
   travelled += segment;
  }
  const GroundRoute finder(1, TRUE);
  for (size_t i = 0; i < samples.size(); ++i)
  {
   Real dx = 0, dy = 0, weight = 0;
   for (Int j = __max(0, (Int)i - 8); j <= __min((Int)samples.size() - 1, (Int)i + 8); ++j)
   {
    const Real w = __max(0.0f, 1.0f - distance(samples[i], samples[j]) / 35.0f);
    dx += normals[j].x * offsets[j] * w;
    dy += normals[j].y * offsets[j] * w;
    weight += w;
   }
   dx /= weight;
   dy /= weight;
   if (i == 0 || i + 1 == samples.size())
   {
    dx = dy = 0;
   }
   Coord3D p = samples[i];
   p.x += dx;
   p.y += dy;
   const Int layer = TheTerrainLogic->getLayerForDestination(&p);
   if (fabsf(dx) + fabsf(dy) > 0.01f && !finder.visible(samples[i], p, layer))
   {
    p = samples[i];
   }
   while (lane.points.size() > 1)
   {
    const Coord3D &a = lane.points[lane.points.size() - 2], &b = lane.points.back();
    if (distance(b, interpolate(a, p, projection(b, a, p))) >= 0.02f)
    {
     break;
    }
    lane.points.pop_back();
   }
   appendUnique(lane.points, p);
  }
  separateCrossings(lane, lanes, strokes);
  lanes.push_back(lane);
 }
}

inline Bool unchanged(const std::vector<Route> &a, const std::vector<Route> &b)
{
 if (a.size() != b.size())
 {
  return FALSE;
 }
 for (size_t i = 0; i < a.size(); ++i)
 {
  if (a[i].source != b[i].source || a[i].target != b[i].target || a[i].points.size() != b[i].points.size())
  {
   return FALSE;
  }
  for (size_t j = 0; j < a[i].points.size(); ++j)
  {
   if (distance(a[i].points[j], b[i].points[j]) > 0.01f || fabsf(a[i].points[j].z - b[i].points[j].z) > 0.01f)
   {
    return FALSE;
   }
  }
 }
 return TRUE;
}

inline const Network &network(std::vector<Route> input)
{
 static Network result;
 // Keep the native trajectory of every source intact, including its flag end.
 result.routes = input;
 result.strokes = input;
 return result;
}
}
