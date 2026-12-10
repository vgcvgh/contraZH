#include "PreRTS.h"
#include "GameClient/InGameUI.h"
#include "GameClient/Keyboard.h"
#include "GameClient/Line2D.h"
#include "GameClient/GameClient.h"
#include "GameClient/Gadget.h"
#include "GameClient/GadgetPushButton.h"
#include "GameClient/Shadow.h"
#include "GameLogic/Module/BodyModule.h"
#include "GameLogic/Module/SpecialPowerModule.h"
#include "GameLogic/TerrainLogic.h"
#include "Common/GlobalData.h"
#include "Common/Player.h"
#include "Common/PlayerList.h"
#include "Common/ThingTemplate.h"
#include "Common/ThingFactory.h"
#include "Common/SpecialPower.h"
#include "Common/NameKeyGenerator.h"
#include "GameClient/GameText.h"
#include "GameClient/ControlBar.h"
#include "GameClient/Display.h"
#include "GameClient/DisplayStringManager.h"
#include "GameClient/Drawable.h"
#include "GameClient/GameWindow.h"
#include "GameClient/GameWindowManager.h"
#include "GameClient/WindowLayout.h"
#include "GameClient/Image.h"
#include "GameClient/Mouse.h"
#include "GameClient/OrderFeedback.h"
#include "GameClient/Shell.h"
#include "GameClient/View.h"
#include "GameLogic/GameLogic.h"
#include "GameLogic/Module/AIUpdate.h"
#include "GameLogic/Module/WorkerAIUpdate.h"
#include "GameLogic/Module/ContainModule.h"
#include "GameLogic/Object.h"
#include "GameLogic/UnitStatus.h"
#include "GameLogic/Weapon.h"
#include "GameClient/UnitStatusHUD.h"
#include "GameClient/ConstructionPreview.h"
#include "GameClient/LocalTooltip.h"
#include "GameLogic/Module/ProductionUpdate.h"
#include "Common/Upgrade.h"
#include <math.h>
#include <set>
#ifdef RTS_GAME_MCP
#include "Common/McpJson.h"
#endif

namespace
{
const Color TEXT_COLOR = 0xFFF0EEE5;
const Color BACKGROUND_COLOR = 0xE610151A;

#ifdef RTS_GAME_MCP
// Only the paused private test instance can override presentation for previews.
const CommandButton *rangePreviewHover = nullptr;
std::vector<Real> drawnRangeRadii;
Int routePreviewStyle = 0;
Int workerCounterPreviewStyle = 0;
Bool routePreviewAlt = FALSE;
Int routeDrawnSegments = 0;
Int routeDrawnFlags = 0;
McpJson drawnWorkerCounters = McpJson::makeArray();
#endif

const CommandButton *rangeHoverCommand = nullptr;
UnsignedInt rangeHoverTime = 0;
struct FadingStatus
{
	UnitStatusInfo effect;
	Real alpha;
	UnsignedInt changed;
	Bool active;
	explicit FadingStatus(const UnitStatusInfo &e) : effect(e), alpha(1), changed(0), active(TRUE) {}
};
std::vector<FadingStatus> fadingStatuses;
std::set<ObjectID> fadingSelection;
ObjectID fadingFocus = INVALID_ID;

Color fadeColor(Color color, Real alpha)
{
	return (color & 0x00FFFFFF) | ((UnsignedInt)(((color >> 24) & 255) * alpha) << 24);
}

void updateStatusFades(std::vector<UnitStatusInfo> &effects, const DrawableList *selection, Object *focus)
{
	std::set<ObjectID> ids;
	for (DrawableList::const_iterator it = selection->begin(); it != selection->end(); ++it)
	{
		if ((*it)->getObject())
		{
			ids.insert((*it)->getObject()->getID());
		}
	}
	const ObjectID id = focus ? focus->getID() : INVALID_ID;
	if (ids != fadingSelection || id != fadingFocus)
	{
		fadingStatuses.clear();
		fadingSelection = ids;
		fadingFocus = id;
	}
	const UnsignedInt now = timeGetTime();
	for (size_t i = 0; i < effects.size(); ++i)
	{
		size_t j = 0;
		while (j < fadingStatuses.size() && fadingStatuses[j].effect.key != effects[i].key)
		{
			++j;
		}
		if (j == fadingStatuses.size())
		{
			fadingStatuses.push_back(FadingStatus(effects[i]));
		}
		fadingStatuses[j].effect = effects[i];
	}
	for (size_t i = 0; i < fadingStatuses.size(); )
	{
		FadingStatus &f = fadingStatuses[i];
		Bool active = FALSE;
		for (size_t j = 0; j < effects.size(); ++j)
		{
			active = active || effects[j].key == f.effect.key;
		}
		if (!active && f.active)
		{
			f.changed = now;
		}
		f.active = active;
		const Real t = active ? 0.0f : __min(1.0f, (now - f.changed) / 180.0f);
		f.alpha = 1.0f - t * t * (3.0f - 2.0f * t);
		if (!f.active && t >= 1.0f)
		{
			fadingStatuses.erase(fadingStatuses.begin() + i);
		}
		else
		{
			++i;
		}
	}
	effects.clear();
	for (size_t i = 0; i < fadingStatuses.size(); ++i)
	{
		effects.push_back(fadingStatuses[i].effect);
	}
}

void collectDisplayedAuraRanges(Object *unit, std::vector<UnitRangeInfo> &ranges, Int depth = 0)
{
	if (!unit || unit->isEffectivelyDead() || depth > 8)
	{
		return;
	}
	DisabledMaskType blocked = MAKE_DISABLED_MASK(DISABLED_HELD);
	FLIP_DISABLEDMASK(blocked);
	if (TEST_DISABLEDMASK_ANY(unit->getDisabledFlags(), blocked))
	{
		return;
	}
	std::vector<UnitRangeInfo> activeRanges;
	collectUnitRanges(unit, activeRanges);
	for (size_t i = 0; i < activeRanges.size(); ++i)
	{
		const Int kind = activeRanges[i].kind;
		if (kind == 4 || kind == 5)
		{
			ranges.push_back(activeRanges[i]);
		}
	}
	const ContainModuleInterface *contain = unit->getContain();
	const ContainedItemsList *items[2] = { contain ? contain->getContainedItemsList() : nullptr,
		contain ? contain->getAddOnList() : nullptr };
	for (Int list = 0; list < 2; ++list)
	{
		if (items[list])
		{
			for (ContainedItemsList::const_iterator it = items[list]->begin(); it != items[list]->end(); ++it)
			{
				collectDisplayedAuraRanges(*it, ranges, depth + 1);
			}
		}
	}
}

void drawRange(std::vector<Shadow *> &decals, size_t &index, const Coord3D &center, Real radius)
{
	if (radius <= 0 || radius >= 10000 || !TheProjectedShadowManager)
	{
		return;
	}
	if (index == decals.size())
	{
		decals.push_back(nullptr);
	}
	if (!decals[index])
	{
		Shadow::ShadowTypeInfo info;
		strcpy(info.m_ShadowName, "AttackRangeLocal32");
		info.m_type = SHADOW_ALPHA_DECAL;
		info.allowWorldAlign = TRUE;
		info.m_sizeX = info.m_sizeY = (radius + 4.0f) * 2.0f;
		info.m_thinRing = TRUE;
		decals[index] = TheProjectedShadowManager->addDecal(&info);
	}
#ifdef RTS_GAME_MCP
	drawnRangeRadii.push_back(radius);
#endif
	Shadow *decal = decals[index++];
	if (decal)
	{
		decal->setPosition(center.x, center.y, TheTerrainLogic->getGroundHeight(center.x, center.y));
		decal->setSize((radius + 4.0f) * 2.0f, (radius + 4.0f) * 2.0f);
		decal->setColor(OrderFeedback::RANGE_RGB);
		decal->setOpacity(210);
		decal->enableShadowRender(TRUE);
	}
}

typedef std::pair<Int, Int> RoutePoint;
typedef std::pair<RoutePoint, RoutePoint> RouteSegment;

void drawRouteFlag(Int x, Int y, Color color, Real scale, Int style)
{
	if (style == 0)
	{
		TheDisplay->drawLine(x, y, x, y - 22, 2.0f, color);
		for (Int k = 0; k < 9; ++k)
		{
			TheDisplay->drawLine(x + 1, y - 22 + k, x + 14 - k, y - 22 + k, 1.0f, color);
		}
		return;
	}
	const Int pole = (Int)(28 * scale);
	const Int w = (Int)(18 * scale), h = (Int)(12 * scale);
	const Int top = y - pole;
	const Color outline = 0xF2080B08;
	TheDisplay->drawLine(x - 4 * scale, y, x + 4 * scale, y, 3 * scale, outline);
	TheDisplay->drawLine(x, y, x, top - 2, 4 * scale, outline);
	TheDisplay->drawLine(x, y - 1, x, top - 2, 1.4f * scale, 0xFFCBCDBD);
	if (style == 3)
	{
		// A compact diamond with a directional notch; the pole fixes its ground anchor.
		const Int r = (Int)(9 * scale), cy = top + r;
		for (Int k = -r; k <= r; ++k)
		{
			const Int half = r - abs(k);
			TheDisplay->drawLine(x - half - 2, cy + k, x + half + 2, cy + k, 2, outline);
			if (half > 1)
			{
				TheDisplay->drawLine(x - half, cy + k, x + half, cy + k, 1, color);
			}
		}
		TheDisplay->drawLine(x - 3 * scale, cy - 4 * scale, x + 2 * scale, cy, 2 * scale, outline);
		TheDisplay->drawLine(x + 2 * scale, cy, x - 3 * scale, cy + 4 * scale, 2 * scale, outline);
		return;
	}
	for (Int k = 0; k <= h; ++k)
	{
		const Int edge = style == 1 ? w - k * w / (h + 1) : w - (h / 2 - abs(k - h / 2)) / 2;
		TheDisplay->drawLine(x + 1, top + k, x + edge + 2, top + k, 3, outline);
	}
	for (Int k = 1; k < h; ++k)
	{
		const Int edge = style == 1 ? w - k * w / (h + 1) : w - (h / 2 - abs(k - h / 2)) / 2;
		TheDisplay->drawLine(x + 2, top + k, x + edge, top + k, 1, color);
	}
	TheDisplay->drawLine(x + 3, top + 2, x + w - 2, top + 2, 1, 0x99FFFFFF);
}

Color queuedRouteColor(const PlayerOrder &order)
{
    return 0xFF000000 | (order.type == GameMessage::MSG_DO_GUARD_POSITION || order.type == GameMessage::MSG_DO_GUARD_OBJECT ? 0x00FFFFFF :
        order.isAttack() ? OrderFeedback::ATTACK_RGB : (order.isAbility() ? 0x007EBCE5 : OrderFeedback::MOVE_RGB));
}

class StatusText
{
public:

	StatusText(std::vector<DisplayString *> &strings, Int fontSize, Bool bold = TRUE) : m_strings(strings), m_next(0)
	{
		m_font = TheWindowManager->winFindFont("Arial", fontSize, bold);
	}

	Int height(const UnicodeString &value, Int wrap)
	{
		DisplayString *measure = TheDisplayStringManager->newDisplayString();
		measure->setFont(m_font);
		measure->setWordWrap(wrap);
		measure->setText(value);
		Int w, h;
		measure->getSize(&w, &h);
		TheDisplayStringManager->freeDisplayString(measure);
		return h;
	}

	void draw(const UnicodeString &text, Int x, Int y, Color color = TEXT_COLOR, Bool center = FALSE, Int wrap = 0, Bool centerY = FALSE)
	{
		if (m_next >= 512)
		{
			return;
		}
		if (m_next == m_strings.size())
		{
			m_strings.push_back(TheDisplayStringManager->newDisplayString());
		}
		DisplayString *str = m_strings[m_next++];
		str->setFont(m_font);
		str->setWordWrap(wrap);
		str->setText(text);
		if (center)
		{
			Int width, height;
			str->getSize(&width, &height);
			x -= width / 2;
			if (centerY)
			{
				y -= height / 2;
			}
		}
		str->draw(x, y, color, 0xFF000000);
	}

private:
	std::vector<DisplayString *> &m_strings;
	size_t m_next;
	GameFont *m_font;
};

Color statusColor(Int disposition)
{
	return disposition < 0 ? (0xFF000000 | OrderFeedback::ATTACK_RGB) :
		(disposition > 0 ? (0xFF000000 | OrderFeedback::MOVE_RGB) : 0xFFE1BD65);
}

void circle(Int x, Int y, Int radius, Real fraction, Color color, Real width)
{
	TheDisplay->drawCircleArc(x, y, (Real)radius, fraction, color, width);
}

Bool visibleUnit(Object *obj, Player *player)
{
	return obj && !obj->isEffectivelyDead() && !obj->getContainedBy() &&
		obj->getShroudedStatus(player->getPlayerIndex()) == OBJECTSHROUD_CLEAR &&
		!(player->getRelationship(obj->getTeam()) == ENEMIES &&
			obj->testStatus(OBJECT_STATUS_STEALTHED) && !obj->testStatus(OBJECT_STATUS_DETECTED));
}

struct SupplyWorkerCount
{
	Int count;
	const Image *icon;
	SupplyWorkerCount() : count(0), icon(nullptr) {}
};

void drawSupplyWorkerCounters(Player *player, StatusText &text, Real scale)
{
	std::map<ObjectID, SupplyWorkerCount> counts;
	for (Object *object = TheGameLogic->getFirstObject(); object; object = object->getNextObject())
	{
		if (object->getControllingPlayer() != player || object->isEffectivelyDead())
		{
			continue;
		}
		if (object->isKindOf(KINDOF_VEHICLE) && object->findUpdateModule(NAMEKEY("SupplyCenterDockUpdate")) &&
			!object->testStatus(OBJECT_STATUS_UNDER_CONSTRUCTION) && !object->testStatus(OBJECT_STATUS_SOLD))
		{
			counts[object->getID()];
		}
		const AIUpdateInterface *ai = object->getAIUpdateInterface();
		const WorkerAIInterface *worker = ai ? ai->getWorkerAIInterface() : nullptr;
		Object *home = worker ? worker->getGatheringCenterForDisplay() : nullptr;
		if (home && home->getControllingPlayer() == player && home->isKindOf(KINDOF_VEHICLE) &&
			home->findUpdateModule(NAMEKEY("SupplyCenterDockUpdate")) &&
			!home->testStatus(OBJECT_STATUS_UNDER_CONSTRUCTION) && !home->testStatus(OBJECT_STATUS_SOLD))
		{
			SupplyWorkerCount &entry = counts[home->getID()];
			++entry.count;
			entry.icon = object->getTemplate()->getButtonImage();
		}
	}
	Int originX, originY;
	TheTacticalView->getOrigin(&originX, &originY);
	const Int width = (Int)(86 * scale), height = (Int)(30 * scale);
	const Int side = height;
	const Image *workerIcon = TheMappedImageCollection->findImageByName("MerserRadarWorker");
	Int style = 2;
#ifdef RTS_GAME_MCP
	if (workerCounterPreviewStyle)
	{
		style = workerCounterPreviewStyle;
	}
#endif
	for (std::map<ObjectID, SupplyWorkerCount>::iterator it = counts.begin(); it != counts.end(); ++it)
	{
		Object *home = TheGameLogic->findObjectByID(it->first);
		if (!visibleUnit(home, player) || !home->getDrawable())
		{
			continue;
		}
		SupplyWorkerCount &entry = it->second;
		if (!workerIcon && !entry.icon)
		{
			const CommandSet *commands = TheControlBar ? TheControlBar->findCommandSet(home->getCommandSetString()) : nullptr;
			for (Int i = 0; commands && i < MAX_COMMANDS_PER_SET; ++i)
			{
				const CommandButton *button = commands->getCommandButton(i);
				const ThingTemplate *unit = button ? button->getThingTemplate() : nullptr;
				if (unit && unit->isKindOf(KINDOF_DOZER) && unit->isKindOf(KINDOF_INFANTRY))
				{
					entry.icon = unit->getButtonImage();
					break;
				}
			}
		}
		const Image *icon = workerIcon ? workerIcon : entry.icon;
		Coord3D position;
		home->getHealthBoxPosition(position);
		home->getDrawable()->addDrawnOffset(&position);
		ICoord2D screen;
		if (!TheTacticalView->worldToScreen(&position, &screen))
		{
			continue;
		}
		const Int x = screen.x - width / 2, y = screen.y - height - (Int)(8 * scale);
		const Int top = style == 2 ? y - side / 2 : y;
		const Int bottom = style == 2 ? y + side + side / 2 : y + height;
		if (x < originX + 4 || top < originY + 4 || x + width > originX + TheTacticalView->getWidth() - 4 ||
			bottom > originY + TheTacticalView->getHeight() - 4)
		{
			continue;
		}
		UnicodeString label;
		label.format(L"%d / 6", entry.count);
		const Int cx = screen.x;
		if (style == 2)
		{
			if (icon)
			{
				TheDisplay->drawImage(icon, cx - side / 2, top, cx - side / 2 + side, top + side);
			}
			text.draw(label, cx, y + side, TEXT_COLOR, TRUE, 0, TRUE);
		}
#ifdef RTS_GAME_MCP
		else
		{
			if (icon)
			{
				TheDisplay->drawImage(icon, x, y, x + side, y + side);
			}
			text.draw(label, x + side + (width - side) / 2, y + height / 2, TEXT_COLOR, TRUE, 0, TRUE);
			if (style == 3)
			{
				const Int pip = (Int)(9 * scale), gap = (Int)(3 * scale);
				const Int left = cx - (6 * pip + 5 * gap) / 2;
				for (Int i = 0; i < 6; ++i)
				{
					TheDisplay->drawFillRect(left + i * (pip + gap), y + height + 2, pip, max(2, (Int)(3 * scale)),
						i < entry.count ? 0xFFD9DECA : 0xBB34382E);
				}
			}
		}
		drawnWorkerCounters.push(McpJson::makeObject().set("id", (UnsignedInt)home->getID())
			.set("count", entry.count).set("target", 6).set("icon", icon ? icon->getName().str() : "")
			.set("style", style).set("x", x).set("y", top).set("w", width).set("h", bottom - top));
#endif
	}
}

void mergeSelectedUnitStatuses(std::vector<UnitStatusInfo> &combined, const std::vector<UnitStatusInfo> &effects)
{
	for (size_t i = 0; i < effects.size(); ++i)
	{
		size_t index = 0;
		while (index < combined.size() && combined[index].key != effects[i].key)
		{
			++index;
		}
		if (index == combined.size())
		{
			combined.push_back(effects[i]);
		}
		else if (effects[i].remainingFrames &&
			(!combined[index].remainingFrames || effects[i].remainingFrames < combined[index].remainingFrames))
		{
			combined[index] = effects[i];
		}
	}
}

void iconDisc(const Image *icon, Int cx, Int cy, Int radius, Real alpha = 1.0f)
{
	TheDisplay->drawImageCircle(nullptr, cx, cy, radius, fadeColor(BACKGROUND_COLOR, alpha));
	if (icon)
	{
		TheDisplay->drawImageCircle(icon, cx, cy, radius - 2, fadeColor(0xFFFFFFFF, alpha));
	}
}

const CommandButton *orderButton(const PlayerOrder &order, Object *object)
{
	const CommandSet *set = TheControlBar ? TheControlBar->findCommandSet(object->getCommandSetString()) : nullptr;
	for (Int i = 0; set && i < MAX_COMMANDS_PER_SET; ++i)
	{
		const CommandButton *button = set->getCommandButton(i);
		if (!button)
		{
			continue;
		}
		const GUICommandType command = button->getCommandType();
		const Bool power = order.type == GameMessage::MSG_DO_SPECIAL_POWER || order.type == GameMessage::MSG_DO_SPECIAL_POWER_AT_LOCATION ||
			order.type == GameMessage::MSG_DO_SPECIAL_POWER_AT_OBJECT || order.type == GameMessage::MSG_DO_SPECIAL_POWER_AT_MULTIPLE_LOCATIONS;
		if (power && order.arguments.size() >= 2 && button->getSpecialPowerTemplate() &&
			button->getSpecialPowerTemplate()->getID() == (UnsignedInt)order.arguments[0].value.integer &&
			button->getOptions() == (UnsignedInt)order.arguments[order.arguments.size() - 2].value.integer)
		{
			return button;
		}
		const Bool weapon = order.type == GameMessage::MSG_DO_WEAPON || order.type == GameMessage::MSG_DO_WEAPON_AT_LOCATION ||
			order.type == GameMessage::MSG_DO_WEAPON_AT_OBJECT;
		if (((weapon && command == GUI_COMMAND_FIRE_WEAPON) ||
			(order.type == GameMessage::MSG_TOGGLE_FIRE_WEAPON && command == GUI_COMMAND_TOGGLE_FIRE_WEAPON) ||
			(order.type == GameMessage::MSG_SWITCH_WEAPONS && command == GUI_COMMAND_SWITCH_WEAPON)) &&
			!order.arguments.empty() && button->getWeaponSlot() == order.arguments[0].value.integer)
		{
			const size_t shots = order.type == GameMessage::MSG_DO_WEAPON ? 1 : 2;
			if (weapon && (order.arguments.size() <= shots ||
				button->getMaxShotsToFire() != order.arguments[shots].value.integer))
			{
				continue;
			}
			return button;
		}
		if ((order.isAttack() && command == GUI_COMMAND_ATTACK_MOVE) ||
			(order.type == GameMessage::MSG_TOGGLE_DEPLOY && command == GUI_COMMAND_TOGGLE_DEPLOY) ||
			(order.type == GameMessage::MSG_INTERNET_HACK && command == GUI_COMMAND_HACK_INTERNET) ||
			(order.type == GameMessage::MSG_EVACUATE && command == GUI_COMMAND_EVACUATE) ||
			(order.type == GameMessage::MSG_EVACUATE_TO_WORK && command == GUI_COMMAND_EVACUATE_TO_WORK) ||
			(order.type == GameMessage::MSG_DO_AUTO_FILL && command == GUI_COMMAND_AUTO_FILL) ||
			((order.type == GameMessage::MSG_COMBATDROP_AT_OBJECT || order.type == GameMessage::MSG_COMBATDROP_AT_LOCATION) && command == GUI_COMMAND_COMBATDROP) ||
			((order.type == GameMessage::MSG_DO_GUARD_OBJECT || order.type == GameMessage::MSG_DO_GUARD_POSITION) &&
			order.arguments.size() >= 2 &&
			((command == GUI_COMMAND_GUARD && order.arguments[1].value.integer == GUARDMODE_NORMAL) ||
			 (command == GUI_COMMAND_GUARD_WITHOUT_PURSUIT && order.arguments[1].value.integer == GUARDMODE_GUARD_WITHOUT_PURSUIT) ||
			 (command == GUI_COMMAND_GUARD_FLYING_UNITS_ONLY && order.arguments[1].value.integer == GUARDMODE_GUARD_FLYING_UNITS_ONLY))))
		{
			return button;
		}
	}
	if (TheControlBar && (order.type == GameMessage::MSG_DO_GUARD_OBJECT ||
		order.type == GameMessage::MSG_DO_GUARD_POSITION) && order.arguments.size() >= 2)
	{
		return TheControlBar->findCommandButton(order.arguments[1].value.integer == GUARDMODE_GUARD_FLYING_UNITS_ONLY ?
			"Command_GuardFlyingUnitsOnly" : "Command_Guard");
	}
	return nullptr;
}

const Image *orderImage(const PlayerOrder &order, Object *object, UnicodeString &name)
{
	name.format(L"%hs", order.label());
	if (order.isMove() || order.isAttack())
	{
		const Image *icon = TheMappedImageCollection->findImageByName(
			order.isAttack() ? "SSQueueAttackLocal" : "SSQueueMoveLocal");
		if (icon)
		{
			return icon;
		}
	}
	if (order.isConstruction() && !order.arguments.empty())
	{
		const ThingTemplate *building = TheThingFactory->findByTemplateID(order.arguments[0].value.integer);
		if (building)
		{
			name = building->getDisplayName();
			return building->getButtonImage();
		}
	}
	const CommandButton *button = orderButton(order, object);
	if (button)
	{
		if (button->getTextLabel().isNotEmpty())
		{
			name = TheGameText->fetch(button->getTextLabel());
		}
		if (button->getButtonImage())
		{
			return button->getButtonImage();
		}
	}
	if (order.isAttack())
	{
		const Image *attackIcon = TheMappedImageCollection->findImageByName("SSAttackSwordsLocal");
		return attackIcon ? attackIcon : TheMappedImageCollection->findImageByName("SSAttackMove2");
	}
	return order.isMove() ? nullptr : object->getTemplate()->getButtonImage();
}

void drawRouteAction(const Image *icon, Int x, Int y, Int size, Color color)
{
	const Int cy = y - size / 2 - 5;
	TheDisplay->drawLine(x, y - 5, x, y, 1.0f, color);
	iconDisc(icon, x, cy, size / 2, 1.0f);
	circle(x, cy, size / 2, 1.0f, color, 1.2f);
}

void statusIcon(const UnitStatusInfo &effect, Int x, Int y, Int size, StatusText *text, Bool details, Real alpha = 1.0f)
{
	const Int radius = size / 2 - 2;
	const Int cx = x + size / 2, cy = y + size / 2;
	const Color color = fadeColor(statusColor(effect.disposition), alpha);
	const Image *icon = effect.icon.isEmpty() ? nullptr : TheMappedImageCollection->findImageByName(effect.icon);
	iconDisc(icon, cx, cy, radius, alpha);
	if (!icon)
	{
		const Int r = radius / 2;
		if (effect.disposition < 0)
		{
			TheDisplay->drawLine(cx + r / 2, cy - r, cx - r / 2, cy, 3.0f, color);
			TheDisplay->drawLine(cx - r / 2, cy, cx + r / 2, cy, 3.0f, color);
			TheDisplay->drawLine(cx + r / 2, cy, cx - r / 2, cy + r, 3.0f, color);
		}
		else
		{
			TheDisplay->drawLine(cx - r, cy - r, cx + r, cy - r, 2.0f, color);
			TheDisplay->drawLine(cx - r, cy - r, cx - r, cy + r / 3, 2.0f, color);
			TheDisplay->drawLine(cx + r, cy - r, cx + r, cy + r / 3, 2.0f, color);
			TheDisplay->drawLine(cx - r, cy + r / 3, cx, cy + r, 2.0f, color);
			TheDisplay->drawLine(cx + r, cy + r / 3, cx, cy + r, 2.0f, color);
		}
	}
	circle(cx, cy, radius, 1.0f, fadeColor(0xFF414950, alpha), 2.0f);
	const Real fraction = effect.durationFrames && effect.remainingFrames ?
		__min(1.0f, (Real)effect.remainingFrames / effect.durationFrames) : 1.0f;
	circle(cx, cy, radius, fraction, color, 2.0f);
	UnicodeString value;
	if (text && details && effect.remainingFrames)
	{
		value.format(L"%.1fs", (Real)effect.remainingFrames / LOGICFRAMES_PER_SECOND);
		text->draw(value, cx, y + size + 1, TEXT_COLOR, TRUE);
	}
	if (text && effect.level > 0)
	{
		value.format(L"%u", effect.level);
		text->draw(value, x + 1, y + 1, fadeColor(0xFFFFD478, alpha));
	}
	if (text && effect.stacks > 1)
	{
		value.format(L"%u", effect.stacks);
		text->draw(value, x + size - 5, y, fadeColor(0xFFFFD478, alpha));
	}
}
}


void setUnitRangeHover(const CommandButton *command)
{
	rangeHoverCommand = command;
	rangeHoverTime = timeGetTime();
}

#ifdef RTS_GAME_MCP
void setRangePreviewHover(const CommandButton *command)
{
	rangePreviewHover = command;
}

McpJson inspectRangePresentation()
{
	McpJson ranges = McpJson::makeArray(), fades = McpJson::makeArray();
	for (size_t i = 0; i < drawnRangeRadii.size(); ++i)
	{
		ranges.push(drawnRangeRadii[i]);
	}
	for (size_t i = 0; i < fadingStatuses.size(); ++i)
	{
		fades.push(McpJson::makeObject().set("key", fadingStatuses[i].effect.key.str())
			.set("alpha", fadingStatuses[i].alpha).set("active", fadingStatuses[i].active));
	}
	return McpJson::makeObject().set("radii", ranges).set("effects", fades).set("color", "FFFFFF")
		.set("worker_counters", drawnWorkerCounters);
}
#endif

#ifdef RTS_GAME_MCP
void setWorkerCounterPreview(Int style)
{
	workerCounterPreviewStyle = max(0, min(3, style));
}

McpJson inspectOrderIcons(Object *object)
{
	McpJson result = McpJson::makeArray();
	const AIUpdateInterface *ai = object ? object->getAIUpdateInterface() : nullptr;
	if (!ai)
	{
		return result;
	}
	const std::vector<PlayerOrder> &queue = ai->getPlayerOrders();
	const PlayerOrder *active = ai->getActivePlayerOrder();
	for (size_t i = 0; i < queue.size() + (active ? 1 : 0); ++i)
	{
		const PlayerOrder &order = active && i == 0 ? *active : queue[i - (active ? 1 : 0)];
		const CommandButton *button = orderButton(order, object);
		UnicodeString name;
		const Image *icon = orderImage(order, object, name);
		result.push(McpJson::makeObject().set("active", active && i == 0)
			.set("command", button ? button->getName().str() : "")
			.set("icon", icon ? icon->getName().str() : "").set("label", order.label()));
	}
	return result;
}

void setRoutePreview(Int style, Bool alt)
{
	routePreviewStyle = __max(0, __min(3, style));
	routePreviewAlt = alt;
}

void inspectRoutePreview(Int &style, Bool &alt, Int &segments, Int &flags)
{
	style = routePreviewStyle;
	alt = routePreviewAlt;
	segments = routeDrawnSegments;
	flags = routeDrawnFlags;
}
#endif

Bool canInspectPrivateActivity(const Object *object)
{
	if (!object || !ThePlayerList || !ThePlayerList->getLocalPlayer())
	{
		return FALSE;
	}
	const Player *local = ThePlayerList->getLocalPlayer();
	if (local->isPlayerObserver() || (TheGameLogic && TheGameLogic->isInReplayGame()))
	{
		const Player *observed = TheControlBar ? TheControlBar->getObservedPlayer() : nullptr;
		return !observed || object->getControllingPlayer() == observed;
	}
	return object->getControllingPlayer() == local;
}

const Image *getUnitActivityImage(Object *object, const UnitActivityInfo &activity)
{
	const CommandSet *set = TheControlBar && object ? TheControlBar->findCommandSet(object->getCommandSetString()) : nullptr;
	const Image *fallback = object ? object->getTemplate()->getButtonImage() : nullptr;
	const UnsignedInt variantMask = OPTION_ONE | OPTION_TWO | OPTION_THREE;
	for (Int i = 0; set && i < MAX_COMMANDS_PER_SET; ++i)
	{
		const CommandButton *button = set->getCommandButton(i);
		if (!button || !button->getButtonImage() || button->getSpecialPowerTemplate() != activity.power)
		{
			continue;
		}
		if ((button->getOptions() & variantMask) == (activity.commandOptions & variantMask))
		{
			return button->getButtonImage();
		}
	}
	return fallback;
}

namespace
{
void drawUnitActivity(Object *object, const UnitActivityInfo &activity, Int cx, Int y, Real scale, StatusText &text)
{
	const Int iconSize = (Int)(38 * scale), barW = (Int)(195 * scale), barH = (Int)(18 * scale);
	Int originX, originY;
	TheTacticalView->getOrigin(&originX, &originY);
	const Int viewRight = originX + TheTacticalView->getWidth();
	const Int viewBottom = originY + TheTacticalView->getHeight();
	const Int totalWidth = iconSize / 2 + barW;
	if (y < originY + 4 || y + iconSize > viewBottom - 4 || totalWidth + 8 > TheTacticalView->getWidth())
	{
		return;
	}
	const Int left = __max(originX + 4, __min(viewRight - totalWidth - 4, cx - totalWidth / 2));
	const Int top = y;
	const Int barX = left + iconSize / 2, barY = top + (iconSize - barH) / 2;
	Real phase = 0.0f;
#if defined(GENERALS_ONLINE_HIGH_FPS_RENDER)
	phase = TheGameLogic->isGamePaused() ? 0.0f : TheGameClient->getLegacyFramePhase();
#endif
	const Real frames = __max(0.0f, (Real)activity.remainingFrames - phase);
	const Real fraction = activity.durationFrames ? __min(1.0f, frames / activity.durationFrames) : 0.0f;
	TheDisplay->drawFillRect(barX, barY, barW, barH, 0xFF050505);
	TheDisplay->drawFillRect(barX + 2, barY + 2, barW - 4, barH - 4, 0xFF343536);
	const Int fill = (Int)((barW - 4) * fraction);
	if (fill > 0)
	{
		TheDisplay->drawFillRect(barX + 2, barY + 2, fill, barH - 4, 0xFF999D9E);
		TheDisplay->drawFillRect(barX + 2, barY + 2, fill, 1, 0xFFAFB2B3);
	}
	TheDisplay->drawImageCircle(nullptr, left + iconSize / 2, top + iconSize / 2, iconSize / 2, 0xFF050505);
	const Image *icon = getUnitActivityImage(object, activity);
	if (icon)
	{
		TheDisplay->drawImageCircle(icon, left + iconSize / 2, top + iconSize / 2, iconSize / 2 - 2);
	}
	UnicodeString value;
	const Real seconds = ceilf(frames * 10.0f / LOGICFRAMES_PER_SECOND) * 0.1f;
	value.format(L"%hs  %.1fs", activity.label, seconds);
	text.draw(value, (left + iconSize + barX + barW) / 2, barY + barH / 2, TEXT_COLOR, TRUE, 0, TRUE);
}
}

Drawable *InGameUI::getFocusedSelectedDrawable() const
{
	if (getAllSelectedDrawables()->size() > 1 && (!TheControlBar || !TheControlBar->getSmartSelectionFocusTemplate()))
	{
		return nullptr;
	}
	Drawable *focus = TheControlBar ? TheControlBar->getSmartSelectionFocusDrawable() : nullptr;
	if (focus && focus->isSelected() && focus->getObject() && !focus->getObject()->isEffectivelyDead() &&
		!focus->getObject()->getContainedBy())
	{
		return focus;
	}
	const DrawableList *selection = getAllSelectedDrawables();
	Drawable *first = nullptr;
	for (DrawableList::const_iterator it = selection->begin(); it != selection->end(); ++it)
	{
		Object *unit = (*it)->getObject();
		if (!unit || unit->isEffectivelyDead() || unit->getContainedBy())
		{
			continue;
		}
		if (!first)
		{
			first = *it;
		}
		if (!TheControlBar || TheControlBar->isSmartSelectionFocused(unit))
		{
			return *it;
		}
	}
	return first;
}

void InGameUI::clearAltInfoDecals()
{
	fadingStatuses.clear();
	fadingSelection.clear();
	rangeHoverCommand = nullptr;
	for (size_t i = 0; i < m_altInfoDecals.size(); ++i)
	{
		if (m_altInfoDecals[i])
		{
			m_altInfoDecals[i]->release();
		}
	}
	m_altInfoDecals.clear();
}

Bool InGameUI::isGameplayOverlayVisible(Bool allowPromotions) const
{
	if (!m_inputEnabled || isQuitMenuVisible() || !TheGameLogic || !TheGameLogic->isInGame() ||
		TheGameLogic->isInShellGame() || !TheWindowManager || TheWindowManager->hasModalWindow())
	{
		return FALSE;
	}
	if (TheShell)
	{
		WindowLayout *options = TheShell->getOptionsLayout(FALSE);
		if (TheShell->isShellActive() || (options && !options->isHidden()))
		{
			return FALSE;
		}
	}
	GameWindow *promotions = TheWindowManager->winGetWindowFromId(nullptr,
		TheNameKeyGenerator->nameToKey("GeneralsExpPoints.wnd:GenExpParent"));
	return allowPromotions || !promotions || promotions->winIsHidden();
}

void collectQueuedRouteLines(std::vector<QueuedRouteLine> &lines)
{
    lines.clear();
    if (!TheInGameUI || !TheGlobalData || !TheGlobalData->m_smartAttackMove ||
        !TheInGameUI->isGameplayOverlayVisible() || !ThePlayerList || !TheTacticalView)
    {
        return;
    }
    Bool alt = TheKeyboard && (TheKeyboard->isKeyDown(KEY_LALT) || TheKeyboard->isKeyDown(KEY_RALT));
#ifdef RTS_GAME_MCP
    alt = alt || (TheGameLogic->isGamePaused() && routePreviewAlt);
#endif
    if (!alt)
    {
        return;
    }
    Player *player = ThePlayerList->getLocalPlayer();
    const DrawableList *selection = TheInGameUI->getAllSelectedDrawables();
    if (!player || !selection)
    {
        return;
    }
    std::set<std::pair<RouteSegment, Color> > drawn;
    for (DrawableList::const_iterator it = selection->begin(); it != selection->end(); ++it)
    {
        Object *object = (*it)->getObject();
        if (!visibleUnit(object, player) || object->getControllingPlayer() != player)
        {
            continue;
        }
        const AIUpdateInterface *ai = object->getAIUpdateInterface();
        if (!ai)
        {
            continue;
        }
        const std::vector<PlayerOrder> &queue = ai->getPlayerOrders();
        const PlayerOrder *active = ai->getActivePlayerOrder();
        if (queue.empty() && (!active || active->feedbackFrame == OrderFeedback::NO_FRAME))
        {
            continue;
        }
        Coord3D previous = *object->getPosition();
        Bool hasPrevious = TRUE;
        for (size_t j = 0; j < queue.size() + (active ? 1 : 0); ++j)
        {
            const PlayerOrder &order = active && j == 0 ? *active : queue[j - (active ? 1 : 0)];
            Coord3D position;
            if (!order.destination(position))
            {
                continue;
            }
            Object *target = TheGameLogic->findObjectByID(order.target());
            if (target && !visibleUnit(target, player))
            {
                hasPrevious = FALSE;
                continue;
            }
            const Color color = queuedRouteColor(order);
            const RoutePoint start((Int)(previous.x * 4), (Int)(previous.y * 4));
            const RoutePoint end((Int)(position.x * 4), (Int)(position.y * 4));
            const RouteSegment key = std::make_pair(start, end);
            if (hasPrevious && start != end && drawn.insert(std::make_pair(key, color)).second)
            {
                QueuedRouteLine line;
                line.from = previous;
                line.to = position;
                line.color = color;
                lines.push_back(line);
            }
            previous = position;
            hasPrevious = TRUE;
        }
    }
}

void InGameUI::drawUnitStatusAndOrders()
{
	static LocalTooltipHover orderHover;
	for (size_t i = 0; i < m_altInfoDecals.size(); ++i)
	{
		if (m_altInfoDecals[i])
		{
			m_altInfoDecals[i]->enableShadowRender(FALSE);
		}
	}

	Int flagStyle = 0;
	Bool previewAlt = FALSE;
#ifdef RTS_GAME_MCP
	drawnRangeRadii.clear();
	drawnWorkerCounters = McpJson::makeArray();
	routeDrawnSegments = routeDrawnFlags = 0;
	if (TheGameLogic && TheGameLogic->isGamePaused())
	{
		flagStyle = routePreviewStyle;
		previewAlt = routePreviewAlt;
	}
#endif
	const Bool altInfo = m_inputEnabled && (previewAlt || (TheKeyboard &&
		(TheKeyboard->isKeyDown(KEY_LALT) || TheKeyboard->isKeyDown(KEY_RALT))));
	if (!isGameplayOverlayVisible() || !TheGlobalData->m_smartAttackMove || !TheGameLogic->isInGame() || TheGameLogic->isInShellGame() ||
		!TheTacticalView || !ThePlayerList || (TheShell && TheShell->isShellActive()))
	{
		orderHover.clear();
		fadingStatuses.clear();
		return;
	}
	Player *player = ThePlayerList->getLocalPlayer();
	if (!player)
	{
		orderHover.clear();
		fadingStatuses.clear();
		return;
	}
	const Int width = TheDisplay->getWidth();
	const Int height = TheDisplay->getHeight();
	const Real scale = __max(0.8f, __min(1.5f, height / 900.0f));
	StatusText text(m_unitStatusStrings, (Int)(12 * scale));
	if (altInfo)
	{
		drawSupplyWorkerCounters(player, text, scale);
	}
	const DrawableList *selection = getAllSelectedDrawables();
	if (!selection || selection->empty())
	{
		orderHover.clear();
		fadingStatuses.clear();
		return;
	}
	size_t rangeIndex = 0;
	const CommandButton *hover = getGUICommand();
	if (!hover)
	{
		hover = timeGetTime() - rangeHoverTime < 150 ? rangeHoverCommand : nullptr;
	}
#ifdef RTS_GAME_MCP
	if (TheGameLogic->isGamePaused() && rangePreviewHover)
	{
		hover = rangePreviewHover;
	}
#endif
	for (DrawableList::const_iterator it = selection->begin(); it != selection->end(); ++it)
	{
		Object *unit = (*it)->getObject();
		if (!visibleUnit(unit, player))
		{
			continue;
		}
		std::vector<UnitRangeInfo> ranges;
		if (unit->testStatus(OBJECT_STATUS_UNDER_CONSTRUCTION))
		{
			collectTemplateRanges(unit->getTemplate(), ranges, unit);
		}
		else if (altInfo)
		{
			ranges.push_back(UnitRangeInfo("Attack range", getUnitAttackRadius(unit), 0));
			collectDisplayedAuraRanges(unit, ranges);
		}
		if (hover && unit->getControllingPlayer() == player)
		{
			if (hover->getSpecialPowerTemplate() && hover->getCommandType() != GUI_COMMAND_FIRE_WEAPON)
			{
				std::vector<UnitRangeInfo> ability;
				collectAbilityRanges(unit, hover->getSpecialPowerTemplate(), ability);
				const Bool targeted = (hover->getOptions() & (NEED_TARGET_POS | COMMAND_OPTION_NEED_OBJECT_TARGET | NEED_N_TARGET_POS)) != 0;
				for (size_t i = 0; i < ability.size(); ++i)
				{
					if (ability[i].kind == 6 || !targeted)
					{
						ranges.push_back(ability[i]);
					}
				}
			}
			else if (hover->getCommandType() == GUI_COMMAND_FIRE_WEAPON)
			{
				const Weapon *weapon = unit->getWeaponInWeaponSlot(hover->getWeaponSlot());
				if (weapon)
				{
					ranges.push_back(UnitRangeInfo("Weapon range", weapon->getAttackRange(unit), 0));
				}
			}
		}
		std::set<Int> shown;
		for (size_t i = 0; i < ranges.size(); ++i)
		{
			if (shown.insert((Int)(ranges[i].radius * 10)).second)
			{
				drawRange(m_altInfoDecals, rangeIndex, *unit->getPosition(), ranges[i].radius);
			}
		}
	}
	std::set<std::pair<RoutePoint, const Image *> > drawnFlags;
	std::map<RoutePoint, Int> stackedIcons;
#ifdef RTS_GAME_MCP
    std::vector<QueuedRouteLine> routeLines;
    collectQueuedRouteLines(routeLines);
    routeDrawnSegments = (Int)routeLines.size();
#endif
	IRegion2D clip;
	TheTacticalView->getOrigin(&clip.lo.x, &clip.lo.y);
	clip.hi.x = clip.lo.x + TheTacticalView->getWidth() - 4;
	clip.hi.y = clip.lo.y + TheTacticalView->getHeight() - 4;
	clip.lo.x += 4;
	clip.lo.y += 4;
	for (DrawableList::const_iterator it = selection->begin(); it != selection->end(); ++it)
	{
		Object *object = (*it)->getObject();
		if (!visibleUnit(object, player) || object->getControllingPlayer() != player)
		{
			continue;
		}
		const AIUpdateInterface *ai = object->getAIUpdateInterface();
		if (!ai)
		{
			continue;
		}
		const std::vector<PlayerOrder> &queue = ai->getPlayerOrders();
		const PlayerOrder *active = ai->getActivePlayerOrder();
		const Bool showActive = active && active->feedbackFrame != OrderFeedback::NO_FRAME;
		const Bool hasRoute = !queue.empty() || showActive;
		if (!hasRoute)
		{
			continue;
		}
		// Include the first current destination in the line, without giving an ordinary move a flag.
		for (size_t j = 0; j < queue.size() + (active ? 1 : 0); ++j)
		{
			const Bool isActive = active && j == 0;
			const PlayerOrder &order = isActive ? *active : queue[j - (active ? 1 : 0)];
			Coord3D position;
			if (!order.destination(position))
			{
				continue;
			}
			Object *target = TheGameLogic->findObjectByID(order.target());
			if (target && !visibleUnit(target, player))
			{
				// Never draw a link through the live position of a hidden target.
				continue;
			}
			const Color color = queuedRouteColor(order);
			ICoord2D screen;
			const Int iconSize = (Int)(24 * scale);
			const Int flagHeight = iconSize + 8;
			const Bool onScreen = TheTacticalView->worldToScreen(&position, &screen) &&
				screen.x > clip.lo.x + 18 * scale && screen.x < clip.hi.x - 23 * scale &&
				screen.y > clip.lo.y + flagHeight && screen.y < clip.hi.y - 4;
			if (!onScreen)
			{
				continue;
			}
			UnicodeString actionName;
			const Image *icon = orderImage(order, object, actionName);
			const RoutePoint point(screen.x / 8, screen.y / 8);
			if ((!isActive || showActive) && onScreen &&
				drawnFlags.insert(std::make_pair(point, icon)).second)
			{
				const Int stack = stackedIcons[point]++;
				const Int iconX = __min(clip.hi.x - iconSize / 2 - 2, screen.x + stack * (iconSize + 3));
				drawRouteAction(icon, iconX, screen.y, iconSize, color);
#ifdef RTS_GAME_MCP
				++routeDrawnFlags;
#endif
			}
		}
	}
	Drawable *focus = getFocusedSelectedDrawable();
	Object *object = focus ? focus->getObject() : nullptr;
	std::vector<UnitStatusInfo> effects;
	if (visibleUnit(object, player))
	{
		collectUnitStatuses(object, effects);
	}
	else
	{
		object = nullptr;
		for (DrawableList::const_iterator it = selection->begin(); it != selection->end(); ++it)
		{
			Object *unit = (*it)->getObject();
			if (visibleUnit(unit, player))
			{
				std::vector<UnitStatusInfo> unitEffects;
				collectUnitStatuses(unit, unitEffects);
				mergeSelectedUnitStatuses(effects, unitEffects);
			}
		}
	}
	updateStatusFades(effects, selection, object);
	const AIUpdateInterface *focusedAI = object ? object->getAIUpdateInterface() : nullptr;
	const Bool ownUnit = object && object->getControllingPlayer() == player;
	const std::vector<PlayerOrder> *orders = focusedAI && ownUnit ? &focusedAI->getPlayerOrders() : nullptr;
	std::vector<const PlayerOrder *> actions;
	if (orders)
	{
		for (size_t i = 0; i < orders->size(); ++i)
		{
			actions.push_back(&(*orders)[i]);
		}
	}
	UnitActivityInfo activity;
	const Bool hasActivity = canInspectPrivateActivity(object) && visibleUnit(object, player) && getUnitActivity(object, activity);
	const Int orderCount = (Int)actions.size();
	if (effects.empty() && orderCount == 0 && !hasActivity)
	{
		orderHover.clear();
		return;
	}
	Int anchorX = width / 2, anchorY = TheTacticalView->getHeight();
	GameWindow *money = TheWindowManager->winGetWindowFromId(nullptr, TheNameKeyGenerator->nameToKey("ControlBar.wnd:MoneyDisplay"));
	if (money && !money->winIsHidden())
	{
		Int x, y, w, h;
		money->winGetScreenPosition(&x, &y);
		money->winGetSize(&w, &h);
		anchorX = x + w / 2;
		anchorY = y;
	}
	const Int size = (Int)(32 * scale), cellW = (Int)(40 * scale), cellH = (Int)(37 * scale);
	const Int columns = __max(1, __min(12, (width - 32) / cellW));
	const Int rows = __max(1, ((Int)effects.size() + columns - 1) / columns);
	const Int lowerY = anchorY - (Int)(16 * scale) - size;
	const Int queueY = lowerY - rows * cellH - (Int)(20 * scale);
	const Int visibleOrders = __min(orderCount, __min(10, columns));
	const Int queueCells = visibleOrders + (orderCount > visibleOrders ? 1 : 0);
	const Int firstSize = (Int)(40 * scale), nextSize = firstSize * 46 / 60;
	const Int queueGap = (Int)(8 * scale);
	const Int queueWidth = queueCells ? firstSize + (queueCells - 1) * (nextSize + queueGap) : 0;
	const Int queueLeft = __max(12, __min(width - queueWidth - 20, anchorX - queueWidth / 2));
	const Int queueCenterY = queueY + firstSize / 2;
	if (hasActivity)
	{
		StatusText activityText(m_unitActivityStrings, (Int)(11 * scale), FALSE);
		const Int activityY = orderCount ? queueY - (Int)(48 * scale) : queueY;
		drawUnitActivity(object, activity, anchorX, activityY, scale, activityText);
	}
	const ICoord2D mouse = TheMouse->getMouseStatus()->pos;
	UnicodeString hoverName, hoverDetail;
	Color hoverColor = TEXT_COLOR;
	Bool hasHover = FALSE;
	Int hoverTop = queueY;
	for (Int i = 0; i < queueCells; ++i)
	{
		const Bool first = i == 0;
		const Int diameter = first ? firstSize : nextSize;
		const Int radius = diameter / 2 - 1;
		const Int cx = first ? queueLeft + firstSize / 2 :
			queueLeft + firstSize + queueGap + (i - 1) * (nextSize + queueGap) + nextSize / 2;
		const Int cy = queueCenterY;
		const Color color = first ? 0xFF87D947 : 0xFFA4ACA5;
		const Real stroke = __max(1.0f, 1.3333f * scale);
		const Int arrowWidth = __max(3, diameter * 9 / 60);
		const Int arrowHeight = __max(3, diameter * 8 / 60);
		UnicodeString name;
		const Image *icon = i < visibleOrders ? orderImage(*actions[i], object, name) : nullptr;
		iconDisc(icon, cx, cy, radius);
		circle(cx, cy, radius + stroke, 1.0f, 0xFF161B16, stroke * 2.0f);
		circle(cx, cy, radius, 1.0f, color, stroke);
		for (Int dy = -arrowHeight; dy <= arrowHeight; ++dy)
		{
			const Real length = arrowWidth * (1.0f - (Real)abs(dy) / arrowHeight);
			if (length > 0.0f)
			{
				TheDisplay->drawLine(cx + radius, cy + dy, cx + radius + (Int)length, cy + dy, 1.0f, color);
			}
		}
		if (i == visibleOrders)
		{
			UnicodeString value;
			value.format(L"+%d", orderCount - visibleOrders);
			text.draw(value, cx, cy, TEXT_COLOR, TRUE, 0, TRUE);
			continue;
		}
		if (!icon)
		{
			const Int r = diameter / 5;
			TheDisplay->drawLine(cx - r, cy, cx + r, cy, 2.0f, color);
			TheDisplay->drawLine(cx, cy - r, cx + r, cy, 2.0f, color);
			TheDisplay->drawLine(cx, cy + r, cx + r, cy, 2.0f, color);
		}
		if (mouse.x >= cx - radius && mouse.x <= cx + radius + arrowWidth &&
			mouse.y >= cy - radius && mouse.y <= cy + radius)
		{
			hasHover = TRUE;
			orderHover.update(object, icon, (UnsignedInt)(i + 1) ^ actions[i]->feedbackFrame, timeGetTime());
			hoverName = name;
			hoverDetail = L"Queued action";
			hoverColor = color;
		}
	}
	for (size_t i = 0; i < effects.size(); ++i)
	{
		const Int row = (Int)i / columns;
		const Int rowCount = __min(columns, (Int)effects.size() - row * columns);
		const Int left = __max(12, __min(width - rowCount * cellW - 12, anchorX - rowCount * cellW / 2));
		const Int x = left + ((Int)i % columns) * cellW + (cellW - size) / 2;
		const Int y = lowerY - row * cellH;
		if (y < 24)
		{
			continue;
		}
		statusIcon(effects[i], x, y, size, &text, FALSE, fadingStatuses[i].alpha);
		if (mouse.x >= x && mouse.x < x + size && mouse.y >= y && mouse.y < y + size && fadingStatuses[i].alpha > 0.5f)
		{
			hasHover = TRUE;
			orderHover.update(this, reinterpret_cast<const void *>(TheNameKeyGenerator->nameToKey(effects[i].key)),
				object ? object->getID() : 0, timeGetTime());
			hoverName.format(L"%hs", effects[i].name.str());
			hoverDetail.format(L"%hs", effects[i].detail.str());
			if (effects[i].remainingFrames)
			{
				UnicodeString duration;
				duration.format(L"\n%.1f s", effects[i].remainingFrames / 30.0f);
				hoverDetail.concat(duration);
			}
			hoverColor = TEXT_COLOR;
			hoverTop = y;
		}
	}
	if (!hasHover)
	{
		orderHover.clear();
	}
	if (hasHover)
	{
		TheMouse->setCursorTooltip(UnicodeString::TheEmptyString);
	}
	if (hasHover && orderHover.ready(timeGetTime()))
	{
		const Int boxWidth = (Int)(260 * scale), padding = (Int)(10 * scale);
		const Int titleHeight = text.height(hoverName, boxWidth - padding * 2);
		const Int detailHeight = text.height(hoverDetail, boxWidth - padding * 2);
		const Int boxHeight = titleHeight + detailHeight + padding * 3;
		const Int x = __max(4, __min(width - boxWidth - 4, mouse.x - boxWidth / 2));
		const Int y = __max(4, hoverTop - boxHeight - padding);
		if (!drawLocalTooltipSkin(x, y, boxWidth, boxHeight))
		{
			TheDisplay->drawFillRect(x, y, boxWidth, boxHeight, 0xFF171B16);
			TheDisplay->drawOpenRect(x, y, boxWidth, boxHeight, 1.0f, 0xFF777A69);
		}
		text.draw(hoverName, x + padding, y + padding, TEXT_COLOR, FALSE, boxWidth - padding * 2);
		text.draw(hoverDetail, x + padding, y + padding * 2 + titleHeight, TEXT_COLOR, FALSE, boxWidth - padding * 2);
	}
}

namespace
{
struct CameoStatus
{
	UnitStatusInfo effect;
	UnsignedInt affected;
	CameoStatus(const UnitStatusInfo &value) : effect(value), affected(1) {}
};

Bool isCameoRank(const UnitStatusInfo &effect)
{
	return effect.key == "VETERAN" || effect.key == "ELITE" || effect.key == "HERO" ||
		effect.key == "LEVEL_FOUR" || effect.key == "LEVEL_FIVE";
}

UnsignedInt collectCameoStatuses(GameWindow *window, std::vector<CameoStatus> &statuses)
{
	statuses.clear();
	if (!TheGlobalData || !TheGlobalData->m_smartAttackMove || !TheControlBar)
	{
		return 0;
	}
	std::vector<Object *> objects;
	TheControlBar->getCameoObjects(window, objects);
	for (size_t i = 0; i < objects.size(); ++i)
	{
		std::vector<UnitStatusInfo> effects;
		collectUnitStatuses(objects[i], effects);
		std::set<AsciiString> seen;
		for (size_t j = 0; j < effects.size(); ++j)
		{
			const UnitStatusInfo &effect = effects[j];
			if (isCameoRank(effect) || !seen.insert(effect.key).second)
			{
				continue;
			}
			size_t index = 0;
			for (; index < statuses.size(); ++index)
			{
				if (statuses[index].effect.key == effect.key)
				{
					++statuses[index].affected;
					// A group timer shows its earliest expiry.
					if (effect.remainingFrames && (!statuses[index].effect.remainingFrames ||
						effect.remainingFrames < statuses[index].effect.remainingFrames))
					{
						statuses[index].effect = effect;
					}
					break;
				}
			}
			if (index == statuses.size())
			{
				statuses.push_back(CameoStatus(effect));
			}
		}
	}
	return (UnsignedInt)objects.size();
}
}

static void drawCameoStatusImage(const UnitStatusInfo &effect, Int x, Int y, Int width, Int height)
{
	TheDisplay->drawFillRect(x, y, width, height, 0xFF111711);
	const Image *image = TheMappedImageCollection->findImageByName(effect.icon);
	if (image)
	{
		const Real scale = __min((Real)width / __max(1, image->getImageWidth()),
			(Real)height / __max(1, image->getImageHeight()));
		const Int w = __max(1, (Int)(image->getImageWidth() * scale));
		const Int h = __max(1, (Int)(image->getImageHeight() * scale));
		TheDisplay->drawImage(image, x + (width - w) / 2, y + (height - h) / 2,
			x + (width + w) / 2, y + (height + h) / 2);
	}
	TheDisplay->drawOpenRect(x - 1, y - 1, width + 2, height + 2, 1.0f, 0xFF080D08);
	if (effect.remainingFrames && effect.durationFrames)
	{
		const Real fraction = __min(1.0f, (Real)effect.remainingFrames / effect.durationFrames);
		TheDisplay->drawFillRect(x, y + height - 2, width, 2, 0xE0080D08);
		TheDisplay->drawFillRect(x, y + height - 2, __max(1, (Int)(width * fraction)), 2, 0xFFF0EEE5);
	}
}

void drawUnitCameoStatuses(GameWindow *window)
{
	if (!TheDisplay || !TheMappedImageCollection || !TheDisplayStringManager || !window)
	{
		return;
	}
	std::vector<CameoStatus> statuses;
	const UnsignedInt total = collectCameoStatuses(window, statuses);
	if (statuses.empty())
	{
		return;
	}
	ICoord2D origin, size;
	window->winGetScreenPosition(&origin.x, &origin.y);
	window->winGetSize(&size.x, &size.y);
	const Int iconWidth = __max(20, __min(40, (size.y * 30 + 48) / 96));
	const Int iconHeight = iconWidth * 4 / 5;
	const Int stride = iconHeight + 3;
	const Int slots = (size.y - 8) / stride;
	if (slots < 1 || size.x < iconWidth + 6)
	{
		return;
	}
	const Int visible = __min((Int)statuses.size(), (Int)statuses.size() > slots ? slots - 1 : slots);
	std::vector<DisplayString *> strings;
	StatusText text(strings, __max(6, iconWidth / 4));
	for (Int i = 0; i < visible; ++i)
	{
		const Int x = origin.x + 3, y = origin.y + 3 + i * stride;
		drawCameoStatusImage(statuses[i].effect, x, y, iconWidth, iconHeight);
		if (statuses[i].affected < total)
		{
			UnicodeString count;
			count.format(L"%u", statuses[i].affected);
			text.draw(count, x + iconWidth - 7, y + iconHeight / 2, TEXT_COLOR);
		}
	}
	if (visible < (Int)statuses.size())
	{
		UnicodeString more;
		more.format(L"+%u", (UnsignedInt)statuses.size() - visible);
		const Int x = origin.x + 3, y = origin.y + 3 + visible * stride;
		TheDisplay->drawFillRect(x, y, iconWidth, iconHeight, 0xF0111711);
		TheDisplay->drawOpenRect(x - 1, y - 1, iconWidth + 2, iconHeight + 2, 1.0f, 0xFF080D08);
		text.draw(more, x + iconWidth / 2, y + iconHeight / 2 - iconWidth / 6, TEXT_COLOR, TRUE);
	}

	for (size_t i = 0; i < strings.size(); ++i)
	{
		TheDisplayStringManager->freeDisplayString(strings[i]);
	}
}

UnicodeString getUnitCameoStatusText(GameWindow *window)
{
	std::vector<CameoStatus> statuses;
	const UnsignedInt total = collectCameoStatuses(window, statuses);
	UnicodeString result;
	for (size_t i = 0; i < statuses.size(); ++i)
	{
		const CameoStatus &status = statuses[i];
		UnicodeString line;
		line.format(L"\n%hs", status.effect.name.str());
		if (total > 1)
		{
			UnicodeString count;
			count.format(L" (%u/%u)", status.affected, total);
			line.concat(count);
		}
		if (status.effect.remainingFrames)
		{
			UnicodeString time;
			time.format(L" - %.1fs", (Real)status.effect.remainingFrames / LOGICFRAMES_PER_SECOND);
			line.concat(time);
		}
		result.concat(line);
	}
	return result;
}

namespace
{
struct ProductionCameoCell
{
	const ProductionEntry *entry;
	const Image *image;
	Int x, y, width, height;
};

const Image *productionIcon(const ProductionEntry *entry)
{
	if (entry->getProductionType() == PRODUCTION_UNIT && entry->getProductionObject())
	{
		return entry->getProductionObject()->getButtonImage();
	}
	return entry->getProductionType() == PRODUCTION_UPGRADE && entry->getProductionUpgrade() ?
		entry->getProductionUpgrade()->getButtonImage() : nullptr;
}

struct ConstructionCameo
{
	Int x, y, width, height;
	Real percent;
};

Bool collectConstructionCameo(GameWindow *window, Object *building, ConstructionCameo &cameo)
{
	if (!building || !building->testStatus(OBJECT_STATUS_UNDER_CONSTRUCTION))
	{
		return FALSE;
	}
	window->winGetScreenPosition(&cameo.x, &cameo.y);
	window->winGetSize(&cameo.width, &cameo.height);
	cameo.percent = __max(0.0f, __min(100.0f, building->getConstructionPercent()));
	return TRUE;
}

void drawCameoScaffolding(const ConstructionCameo &cameo)
{
	const Int left = cameo.x, right = cameo.x + cameo.width - 1;
	const Int top = cameo.y, bottom = cameo.y + cameo.height - 1;
	const Real stroke = __max(1.0f, __min(2.0f, cameo.height / 90.0f));
	const Color steel = 0x80C7C5AF;
	for (Int level = 0; level <= 3; ++level)
	{
		const Int y = top + (bottom - top) * level / 3;
		TheDisplay->drawLine(left, y, right, y, stroke, steel);
	}
	for (Int post = 0; post <= 2; ++post)
	{
		const Int x = left + (right - left) * post / 2;
		TheDisplay->drawLine(x, top, x, bottom, stroke, steel);
	}
	for (Int level = 0; level < 3; ++level)
	{
		const Int y1 = top + (bottom - top) * level / 3;
		const Int y2 = top + (bottom - top) * (level + 1) / 3;
		for (Int bay = 0; bay < 2; ++bay)
		{
			const Int x1 = left + (right - left) * bay / 2;
			const Int x2 = left + (right - left) * (bay + 1) / 2;
			TheDisplay->drawLine(x1, y1, x2, y2, stroke, 0x608F968B);
			TheDisplay->drawLine(x1, y2, x2, y1, stroke, 0x608F968B);
		}
	}
}

Object *collectProductionCameo(GameWindow *window, Bool queueGrid,
	std::vector<ProductionCameoCell> &cells, Int &overflow, Int &gridSize)
{
	overflow = 0;
	gridSize = 2;
	if (!window || !TheInGameUI || !TheControlBar || !TheInGameUI->isGameplayOverlayVisible() ||
		TheWindowManager->isHidden(window))
	{
		return nullptr;
	}
	std::vector<Object *> objects;
	TheControlBar->getCameoObjects(window, objects);
	if (objects.size() != 1 || !canInspectPrivateActivity(objects[0]))
	{
		return nullptr;
	}
	Object *building = objects[0];
	ProductionUpdateInterface *production = ProductionUpdate::getProductionUpdateInterfaceFromObject(building);
	if (!production || building->testStatus(OBJECT_STATUS_UNDER_CONSTRUCTION))
	{
		return building->isKindOf(KINDOF_STRUCTURE) ? building : nullptr;
	}
	Int x, y, width, height;
	window->winGetScreenPosition(&x, &y);
	window->winGetSize(&width, &height);
	const Int gridWidth = __max(3, width), gridHeight = __max(3, height);
	const Int limit = queueGrid ? 9 : 1;
	if (queueGrid)
	{
		Int count = 0;
		for (const ProductionEntry *entry = TheControlBar->nextVisibleProduction(building, nullptr); entry;
			entry = TheControlBar->nextVisibleProduction(building, entry))
		{
			if (++count > 4)
			{
				gridSize = 3;
				break;
			}
		}
	}
	for (const ProductionEntry *entry = TheControlBar->nextVisibleProduction(building, nullptr); entry;
		entry = TheControlBar->nextVisibleProduction(building, entry))
	{
		if ((Int)cells.size() == limit)
		{
			++overflow;
			continue;
		}
		ProductionCameoCell cell;
		cell.entry = entry;
		cell.image = productionIcon(entry);
		const Int index = (Int)cells.size(), column = index % gridSize, row = index / gridSize;
		cell.x = x + (queueGrid ? column * gridWidth / gridSize : 0);
		cell.y = y + (queueGrid ? row * gridHeight / gridSize : 0);
		cell.width = __max(1, queueGrid ? (column + 1) * gridWidth / gridSize - column * gridWidth / gridSize : width / 4);
		cell.height = __max(1, queueGrid ? (row + 1) * gridHeight / gridSize - row * gridHeight / gridSize : height / 4);
		cells.push_back(cell);
		if (!queueGrid)
		{
			break;
		}
	}
	return building;
}

void drawProductionCameoTimer(Object *building, ProductionUpdateInterface *production,
	const ProductionCameoCell &cell)
{
	Real complete = 0.0f;
	const Int frames = production->getRemainingProductionFrames(cell.entry, &complete);
	UnicodeString label;
	DisabledMaskType blocked = building->getDisabledFlags();
	blocked.clear(DISABLED_HELD);
	if (building->getContainedBy() || blocked.any())
	{
		label = UnicodeString(L"II");
	}
	else if (frames < 0)
	{
		label = UnicodeString(L"...");
	}
	else
	{
		label.format(L"%d", __max(1, (frames + LOGICFRAMES_PER_SECOND - 1) / LOGICFRAMES_PER_SECOND));
	}
	if (frames > 0 && !building->getContainedBy() && !blocked.any())
	{
#if defined(GENERALS_ONLINE_HIGH_FPS_RENDER)
		if (!TheGameLogic->isGamePaused())
		{
			complete += TheGameClient->getLegacyFramePhase() * (100.0f - complete) / frames;
		}
#endif
	}
	TheDisplay->drawSmoothRectClock(cell.x, cell.y, cell.width, cell.height, __min(100.0f, complete), 0x88000000, TRUE);
	DisplayString *timer = TheDisplayStringManager->newDisplayString();
	timer->setFont(TheFontLibrary->getFont("Arial", __max(6, cell.height / 4), TRUE));
	timer->setText(label);
	Int tw, th;
	timer->getSize(&tw, &th);
	if (tw <= cell.width && th <= cell.height)
	{
		timer->draw(cell.x + (cell.width - tw) / 2, cell.y + (cell.height - th) / 2, 0xFFFFFFFF, 0xFF000000);
	}
	TheDisplayStringManager->freeDisplayString(timer);
}
}

void drawBuildingProductionIcons(Object *building, const IRegion2D &bar)
{
	if (!TheControlBar || !TheInGameUI || !TheInGameUI->isGameplayOverlayVisible() ||
		building->isContained() || building->testStatus(OBJECT_STATUS_SOLD))
	{
		return;
	}
	const Real scale = __max(0.8f, __min(1.5f, TheDisplay->getHeight() / 900.0f));
	const Int width = (Int)(37 * scale), height = (Int)(29 * scale), gap = __max(2, (Int)(3 * scale));
	ProductionUpdateInterface *production = building->getProductionUpdateInterface();
	const ProductionEntry *entry = TheControlBar->nextVisibleProduction(building, nullptr);
	for (Int slot = 0; entry && slot < 2; ++slot, entry = TheControlBar->nextVisibleProduction(building, entry))
	{
		ProductionCameoCell cell = {entry, productionIcon(entry), bar.lo.x + slot * (width + gap),
			bar.lo.y - height - gap, width, height};
		if (cell.image)
		{
			TheDisplay->drawImage(cell.image, cell.x, cell.y, cell.x + width, cell.y + height);
			if (entry == production->firstProduction())
			{
				drawProductionCameoTimer(building, production, cell);
			}
		}
	}
}

const ProductionEntry *getProductionCameoAt(GameWindow *window, Int x, Int y, Object *&producer)
{
	std::vector<ProductionCameoCell> cells;
	Int overflow, gridSize;
	producer = collectProductionCameo(window, TRUE, cells, overflow, gridSize);
	if (!producer || !producer->isLocallyControlled())
	{
		return nullptr;
	}
	for (size_t i = 0; i < cells.size(); ++i)
	{
		const ProductionCameoCell &cell = cells[i];
		if (x >= cell.x && x < cell.x + cell.width && y >= cell.y && y < cell.y + cell.height)
		{
			return cell.entry;
		}
	}
	return nullptr;
}

void drawCameoSelectionOutline(GameWindow *window)
{
	if (!window || !TheGlobalData->m_smartAttackMove || !window->winGetEnabled())
	{
		return;
	}
	const UnsignedInt state = window->winGetInstanceData()->getState();
	const Bool selected = BitIsSet(state, WIN_STATE_SELECTED) != 0;
	const Bool hovered = BitIsSet(state, WIN_STATE_HILITED) != 0;
	if (!selected && !hovered && !BitIsSet(window->winGetStatus(), WIN_STATUS_FLASHING))
	{
		return;
	}
	Int x, y, width, height;
	window->winGetScreenPosition(&x, &y);
	window->winGetSize(&width, &height);
	const Int thickness = selected ? __max(2, TheDisplay->getHeight() / 540) : 1;
	TheDisplay->drawOpenRect(x, y, width, height, thickness + 2, 0xFF171A14);
	TheDisplay->drawOpenRect(x + 1, y + 1, width - 2, height - 2, thickness,
		selected ? 0xFFF3EBCF : 0xFFB7AC86);
}

void drawUnitProduction(GameWindow *window, Bool queueGrid)
{
	std::vector<ProductionCameoCell> cells;
	Int overflow, gridSize;
	Object *building = collectProductionCameo(window, queueGrid, cells, overflow, gridSize);
	if (!building)
	{
		return;
	}
	Int x, y, width, height;
	window->winGetScreenPosition(&x, &y);
	window->winGetSize(&width, &height);
	const Color border = 0xFFAAA052;
	ConstructionCameo construction;
	if (collectConstructionCameo(window, building, construction))
	{
		TheDisplay->drawSmoothRectClock(construction.x, construction.y, construction.width,
			construction.height, construction.percent, 0x99000000, TRUE);
		drawCameoScaffolding(construction);
		UnicodeString label;
		if (showConstructionTimer())
		{
			label.format(L"%.1f s", constructionSecondsRemaining(building));
		}
		else
		{
			label.format(L"%.0f%%", construction.percent);
		}
		DisplayString *text = TheDisplayStringManager->newDisplayString();
		const Int fontSize = __max(6, __min(construction.height / 4, construction.width / 7));
		text->setFont(TheFontLibrary->getFont("Arial", fontSize, TRUE));
		text->setText(label);
		Int tw, th;
		text->getSize(&tw, &th);
		if (tw <= construction.width && th <= construction.height)
		{
			text->draw(construction.x + (construction.width - tw) / 2,
				construction.y + (construction.height - th) / 2, 0xFFFFFFFF, 0xFF000000);
		}
		TheDisplayStringManager->freeDisplayString(text);
		TheDisplay->drawOpenRect(x, y, width, height, 1.0f, border);
		return;
	}
	if (cells.empty())
	{
		if (queueGrid && building->isKindOf(KINDOF_STRUCTURE))
		{
			TheDisplay->drawOpenRect(x, y, width, height, 1.0f, border);
		}
		return;
	}
	ProductionUpdateInterface *production = building->getProductionUpdateInterface();
	for (size_t i = 0; i < cells.size(); ++i)
	{
		const ProductionCameoCell &cell = cells[i];
		if (cell.image)
		{
			TheDisplay->drawImage(cell.image, cell.x, cell.y, cell.x + cell.width, cell.y + cell.height);
		}
		if (queueGrid && !building->isKindOf(KINDOF_STRUCTURE))
		{
			TheDisplay->drawOpenRect(cell.x, cell.y, cell.width, cell.height, 1.0f, border);
		}
		if (cell.entry == production->firstProduction())
		{
			drawProductionCameoTimer(building, production, cell);
		}
	}
	if (overflow > 0)
	{
		const ProductionCameoCell &cell = cells.back();
		UnicodeString label;
		label.format(L"+%d", overflow);
		DisplayString *more = TheDisplayStringManager->newDisplayString();
		more->setFont(TheFontLibrary->getFont("Arial", __max(6, cell.height / 3), TRUE));
		more->setText(label);
		Int tw, th;
		more->getSize(&tw, &th);
		if (tw + 2 <= cell.width && th <= cell.height)
		{
			TheDisplay->drawFillRect(cell.x + cell.width - tw - 2, cell.y + cell.height - th, tw + 2, th, 0xD0101510);
			more->draw(cell.x + cell.width - tw - 1, cell.y + cell.height - th, 0xFFFFFFFF, 0xFF000000);
		}
		TheDisplayStringManager->freeDisplayString(more);
	}
	if (queueGrid && building->isKindOf(KINDOF_STRUCTURE))
	{
		TheDisplay->drawOpenRect(x, y, width, height, 1.0f, border);
		for (Int i = 1; i < gridSize; ++i)
		{
			TheDisplay->drawFillRect(x + i * width / gridSize, y, 1, height, border);
			TheDisplay->drawFillRect(x, y + i * height / gridSize, width, 1, border);
		}
	}
}

#ifdef RTS_GAME_MCP
McpJson inspectUnitProduction(GameWindow *window, Bool queueGrid)
{
	std::vector<ProductionCameoCell> cells;
	Int overflow, gridSize;
	Object *building = collectProductionCameo(window, queueGrid, cells, overflow, gridSize);
	McpJson result = McpJson::makeArray();
	ProductionUpdateInterface *production = building ? building->getProductionUpdateInterface() : nullptr;
	for (size_t i = 0; i < cells.size(); ++i)
	{
		const ProductionCameoCell &cell = cells[i];
		Real complete = 0.0f;
		const Bool active = cell.entry == production->firstProduction();
		const Int frames = active ? production->getRemainingProductionFrames(cell.entry, &complete) : -1;
		result.push(McpJson::makeObject().set("id", (Int)cell.entry->getProductionID())
			.set("type", (Int)cell.entry->getProductionType()).set("image", cell.image ? cell.image->getName().str() : "")
			.set("x", cell.x).set("y", cell.y).set("w", cell.width).set("h", cell.height)
			.set("active", active).set("frames", frames).set("percent", complete));
	}
	McpJson constructionState = McpJson::makeObject();
	ConstructionCameo construction;
	if (collectConstructionCameo(window, building, construction))
	{
		constructionState.set("percent", construction.percent)
			.set("seconds", constructionSecondsRemaining(building)).set("show_seconds", showConstructionTimer())
			.set("x", construction.x).set("y", construction.y)
			.set("w", construction.width).set("h", construction.height);
	}
	return McpJson::makeObject().set("cells", result).set("overflow", overflow)
		.set("construction", constructionState);
}
#endif
