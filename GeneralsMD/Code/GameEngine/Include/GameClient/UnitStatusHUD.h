#pragma once
#include "Common/UnicodeString.h"
#include "Lib/BaseType.h"
#include "GameClient/Color.h"
#include <vector>
struct QueuedRouteLine
{
    Coord3D from, to;
    Color color;
};
void collectQueuedRouteLines(std::vector<QueuedRouteLine> &lines);
class GameWindow;
void drawUnitCameoStatuses(GameWindow *window);
void drawCameoSelectionOutline(GameWindow *window);
void drawUnitProduction(GameWindow *window, Bool queueGrid = FALSE);
UnicodeString getUnitCameoStatusText(GameWindow *window);

class Object;
Bool canInspectPrivateActivity(const Object *object);
void drawBuildingProductionIcons(Object *building, const IRegion2D &bar);
class ProductionEntry;
const ProductionEntry *getProductionCameoAt(GameWindow *window, Int x, Int y, Object *&producer);
class Image;
struct UnitActivityInfo;
const Image *getUnitActivityImage(Object *object, const UnitActivityInfo &activity);

#ifdef RTS_GAME_MCP
void setRoutePreview(Int style, Bool alt);
void inspectRoutePreview(Int &style, Bool &alt, Int &segments, Int &flags);
#endif

class CommandButton;
void setUnitRangeHover(const CommandButton *command);

#ifdef RTS_GAME_MCP
class McpJson;
McpJson inspectUnitProduction(GameWindow *window, Bool queueGrid);
void setRangePreviewHover(const CommandButton *command);
void setWorkerCounterPreview(Int style);
McpJson inspectRangePresentation();
McpJson inspectOrderIcons(Object *object);
#endif
