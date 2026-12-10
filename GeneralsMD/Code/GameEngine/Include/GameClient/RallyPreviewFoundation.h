#pragma once

#include "GameClient/SelectionFoundationMetrics.h"
#include "GameClient/Drawable.h"
#include "Common/DrawModule.h"
#include "GameLogic/RallyPath.h"

namespace RallyPreviewPath
{
inline RallyPath::Footprint routingBorder(Object *building)
{
	const Real padding = SelectionFoundation::outlineClearance + SelectionFoundation::rallyClearance;
	RallyPath::Footprint border(building, padding);
	Drawable *draw = building->getDrawable();
	for (DrawModule **module = draw ? draw->getDrawModules() : nullptr; module && *module; ++module)
	{
		ObjectDrawInterface *part = (*module)->getObjectDrawInterface();
		Coord3D center;
		Coord2D axis, size;
		if (part && part->getSelectionFoundation(center, axis, size))
		{
			border.center = center;
			border.c = axis.x;
			border.s = axis.y;
			border.rx = size.x + padding;
			border.ry = size.y + padding;
			break;
		}
	}
	return border;
}

inline void keepFlagOutside(Object *source, Coord3D &position)
{
	if (source->isKindOf(KINDOF_STRUCTURE))
	{
		const RallyPath::Footprint border = routingBorder(source);
		if (border.contains(position))
		{
			const Coord3D edge = border.corridorExit(position, position);
			position.x = edge.x;
			position.y = edge.y;
			position.z = TheTerrainLogic->getLayerHeight(edge.x, edge.y, TheTerrainLogic->getLayerForDestination(&edge));
		}
	}
}
}
