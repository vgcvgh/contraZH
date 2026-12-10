/*
**	Command & Conquer Generals Zero Hour(tm)
**	Copyright 2025 Electronic Arts Inc.
**
**	This program is free software: you can redistribute it and/or modify
**	it under the terms of the GNU General Public License as published by
**	the Free Software Foundation, either version 3 of the License, or
**	(at your option) any later version.
**
**	This program is distributed in the hope that it will be useful,
**	but WITHOUT ANY WARRANTY; without even the implied warranty of
**	MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
**	GNU General Public License for more details.
**
**	You should have received a copy of the GNU General Public License
**	along with this program.  If not, see <http://www.gnu.org/licenses/>.
*/

// GameMcpCmdObjects.cpp
// Object inspection commands of the MCP bridge.

#include "PreRTS.h"	// This must go first in EVERY cpp file in the GameEngine

#ifdef RTS_GAME_MCP

#define DEFINE_WEAPONSLOTTYPE_NAMES

#include "GameMcpCommands.h"
#include "GameClient/WindowLayout.h"
#include "GameClient/GadgetCheckBox.h"
#include "Common/ActionManager.h"
#include "GameLogic/Module/WorkerAIUpdate.h"

#include "Common/GlobalData.h"
#include "Common/GameEngine.h"
#include "Common/GameMcp.h"
#include "Common/KindOf.h"
#include "Common/NameKeyGenerator.h"
#include "Common/Player.h"
#include "Common/PlayerList.h"
#include "Common/Radar.h"
#include "Common/Team.h"
#include "Common/ThingFactory.h"
#include "Common/ThingTemplate.h"
#include "Common/Upgrade.h"
#include "Common/SpecialPower.h"
#include "GameClient/Drawable.h"
#include "GameClient/InGameUI.h"
#include "GameClient/View.h"
#include "GameLogic/TerrainLogic.h"
#include "GameLogic/AI.h"
#include "GameLogic/AIPathfind.h"
#include "GameClient/ControlBar.h"
#include "GameClient/Shell.h"
#include "GameClient/Image.h"
#include "GameClient/Mouse.h"
#include "GameClient/HotKey.h"
#include "GameClient/KeyDefs.h"
#include "GameClient/Keyboard.h"
#include "GameClient/GameWindow.h"
#include "GameClient/GameWindowManager.h"
#include "Common/MessageStream.h"
#include "GameLogic/Module/ConvertToHijackedVehicleCrateCollide.h"
#include "GameLogic/Module/DozerAIUpdate.h"
#include "GameLogic/ArmorSet.h"
#include "GameLogic/ExperienceTracker.h"
#include "GameLogic/GameLogic.h"
#include "GameLogic/Module/AIUpdate.h"
#include "GameLogic/Module/BehaviorModule.h"
#include "GameLogic/Module/BodyModule.h"
#include "GameLogic/Module/ContainModule.h"
#include "GameLogic/Module/PhysicsUpdate.h"
#include "GameLogic/Module/ProductionUpdate.h"
#include "GameLogic/Module/SpecialPowerModule.h"
#include "GameLogic/Object.h"
#include "GameLogic/UnitStatus.h"
#include "GameClient/UnitStatusHUD.h"
#include "GameClient/ConstructionPreview.h"
#include "Common/BuildAssistant.h"
#include "GameLogic/Weapon.h"
#include "GameLogic/WeaponSet.h"
#include "GameLogic/WeaponStatus.h"

#include <math.h>

extern HWND ApplicationHWnd;

namespace
{

const char *const WEAPON_STATUS_NAMES[] = { "READY_TO_FIRE", "OUT_OF_AMMO", "BETWEEN_FIRING_SHOTS", "RELOADING_CLIP", "PRE_ATTACK" };
static_assert(ARRAY_SIZE(WEAPON_STATUS_NAMES) == WEAPON_STATUS_COUNT, "Incorrect array size");

const char *const DAMAGE_STATE_NAMES[] = { "PRISTINE", "DAMAGED", "REALLYDAMAGED", "RUBBLE" };

double degrees(Real radians)
{
	return radians * 180.0 / PI;
}

std::string keyName(NameKeyType key)
{
	return TheNameKeyGenerator->keyToName(key).str();
}

/// One line per object, for lists.
McpJson describeBrief(const Object *object)
{
	McpJson row = McpJson::makeObject();
	row.set("id", (unsigned int)object->getID());
	row.set("template", object->getTemplate()->getName().str());
	if (object->getName().isNotEmpty()) {
		row.set("name", object->getName().str());
	}
	row.set("owner", gameMcpPlayerName(object->getControllingPlayer()));
	if (ThePlayerList && ThePlayerList->getLocalPlayer())
	{
		row.set("local_shroud", (Int)object->getShroudedStatus(ThePlayerList->getLocalPlayer()->getPlayerIndex()));
	}
	row.set("position", gameMcpCoord(*object->getPosition()));
	row.set("angle", degrees(object->getOrientation()));
	const BodyModuleInterface *body = object->getBodyModule();
	if (body) {
		row.set("health", body->getHealth()).set("max_health", body->getMaxHealth());
	}
	if (object->isEffectivelyDead()) {
		row.set("dead", true);
	}
	if (object->getContainedBy()) {
		row.set("contained_by", (unsigned int)object->getContainedBy()->getID());
	}
	return row;
}

McpJson describeWeapons(const Object *object)
{
	McpJson weapons = McpJson::makeArray();
	WeaponSlotType currentSlot = PRIMARY_WEAPON;
	const Weapon *current = object->getCurrentWeapon(&currentSlot);
	for (Int slot = 0; slot < WEAPONSLOT_COUNT; slot++) {
		const Weapon *weapon = object->getWeaponInWeaponSlot((WeaponSlotType)slot);
		if (weapon == nullptr) {
			continue;
		}
		const WeaponStatus status = weapon->getStatus();
		McpJson entry = McpJson::makeObject();
		entry.set("slot", TheWeaponSlotTypeNames[slot]);
		entry.set("name", weapon->getName().str());
		entry.set("current", current != nullptr && slot == (Int)currentSlot);
		entry.set("status", status >= 0 && status < WEAPON_STATUS_COUNT ? WEAPON_STATUS_NAMES[status] : "?");
		entry.set("ammo", weapon->getRemainingAmmo()).set("clip_size", weapon->getClipSize());
		entry.set("range", weapon->getAttackRange(object));
		entry.set("next_shot_frame", weapon->getPossibleNextShotFrame()).set("last_shot_frame", weapon->getLastShotFrame());
		entry.set("clip_reload_frames", weapon->getClipReloadTime(object));
		weapons.push(entry);
	}
	return weapons;
}

McpJson describeAI(const Object *object)
{
	const AIUpdateInterface *ai = object->getAIUpdateInterface();
	if (ai == nullptr) {
		return McpJson();
	}
	McpJson result = McpJson::makeObject();
	result.set("state", ai->getCurrentStateName().str());
	McpJson orders = McpJson::makeArray();
	const std::vector<PlayerOrder> &queue = ai->getPlayerOrders();
	for (size_t i = 0; i < queue.size(); ++i)
	{
		McpJson order = McpJson::makeObject().set("action", queue[i].label()).set("type", (Int)queue[i].type).set("target", (UnsignedInt)queue[i].target());
		Coord3D pos;
		if (queue[i].destination(pos))
		{
			order.set("position", gameMcpCoord(pos));
		}
		orders.push(order);
	}
	result.set("order_queue", orders);
	const PlayerOrder *active = ai->getActivePlayerOrder();
	result.set("active_order", active ? active->label() : "");
	result.set("state_type", (int)ai->getAIStateType());
	result.set("idle", ai->isIdle() != FALSE).set("moving", ai->isMoving() != FALSE).set("attacking", ai->isAttacking() != FALSE);
	result.set("last_command_source", (int)ai->getLastCommandSource());
	result.set("move_attack_target", (UnsignedInt)ai->getMoveAttackTargetID());
	result.set("speed", ai->getCurLocomotorSpeed());
	AIUpdateInterface *mutableAI = const_cast<AIUpdateInterface *>(ai);
	SupplyTruckAIInterface *supply = mutableAI->getSupplyTruckAIInterface();
	if (supply)
	{
		result.set("supply_boxes", supply->getNumberBoxes()).set("preferred_dock", (UnsignedInt)supply->getPreferredDockID());
	}
	if (mutableAI->getWorkerAIInterface())
	{
		WorkerAIUpdate *worker = static_cast<WorkerAIUpdate *>(mutableAI);
		Object *home = worker->getSupplyHome();
		result.set("supply_home", home ? (UnsignedInt)home->getID() : 0);
		result.set("supply_home_active", worker->isSupplyHomeActive() != FALSE);
		result.set("following_supply_home", worker->isFollowingSupplyHome() != FALSE);
	}
	result.set("producer", (UnsignedInt)object->getProducerID());
	result.set("production_follow", (UnsignedInt)ai->getProductionFollowID());
	DozerAIInterface *builder = mutableAI->getDozerAIInterface();
	if (builder)
	{
		result.set("builder_task", (Int)builder->getCurrentTask());
		result.set("build_target", (UnsignedInt)builder->getTaskTarget(DOZER_TASK_BUILD));
		result.set("build_phase", (Int)builder->getBuildSubTask());
		const Coord3D *dock = builder->getDockPoint(DOZER_TASK_BUILD, DOZER_DOCK_POINT_ACTION);
		if (dock)
		{
			result.set("build_dock", gameMcpCoord(*dock));
		}
	}
	AIAttackMoveToState *attackMove = mutableAI->getAttackMoveState();
	result.set("attack_cohort", attackMove ? attackMove->getCohortID() : 0);
	result.set("holding_for_army", attackMove && attackMove->isHoldingForCohort());
	McpJson turrets = McpJson::makeArray();
	for (Int i = 0; i < MAX_TURRETS; ++i)
	{
		Real angle = 0.0f, pitch = 0.0f;
		if (ai->getTurretRotAndPitch((WhichTurretType)i, &angle, &pitch))
		{
			Object *target = mutableAI->getTurretTargetObject((WhichTurretType)i, FALSE);
			turrets.push(McpJson::makeObject().set("index", i).set("angle", angle).set("target", target ? (int)target->getID() : 0));
		}
	}
	result.set("turrets", turrets).set("stationary_fire", ai->mustHoldStillToFire()).set("hold_fire", ai->isFireSuppressedByHoldFire());

	Object *attackMoveTarget = attackMove ? attackMove->getAttackMoveTarget() : nullptr;
	result.set("attack_move_target", attackMoveTarget ? (UnsignedInt)attackMoveTarget->getID() : 0);
	const Object *goal = mutableAI->getGoalObject();
	if (goal) {
		result.set("goal_object", (unsigned int)goal->getID());
	}
	const Coord3D *goalPos = ai->getGoalPosition();
	if (goalPos && (goalPos->x != 0 || goalPos->y != 0)) {
		result.set("goal_position", gameMcpCoord(*goalPos));
	}
	return result;
}

McpJson describeModules(const Object *object)
{
	McpJson modules = McpJson::makeArray();
	for (BehaviorModule **m = object->getBehaviorModules(); m && *m; ++m) {
		modules.push(McpJson::makeObject().set("module", keyName((*m)->getModuleNameKey())).set("tag", keyName((*m)->getModuleTagNameKey())));
	}
	return modules;
}

McpJson describeSpecialPowers(const Object *object)
{
	McpJson powers = McpJson::makeArray();
	for (BehaviorModule **m = object->getBehaviorModules(); m && *m; ++m) {
		const SpecialPowerModuleInterface *power = (*m)->getSpecialPower();
		if (power == nullptr) {
			continue;
		}
		powers.push(McpJson::makeObject().set("power", power->getPowerName().str()).set("ready", power->isReady() != FALSE)
			.set("percent_ready", power->getPercentReady()).set("ready_frame", power->getReadyFrame()));
	}
	return powers;
}

McpJson describeProduction(Object *object)
{
	ProductionUpdateInterface *production = object->getProductionUpdateInterface();
	if (production == nullptr) {
		return McpJson();
	}
	McpJson queue = McpJson::makeArray();
	for (const ProductionEntry *entry = production->firstProduction(); entry; entry = production->nextProduction(entry)) {
		McpJson row = McpJson::makeObject();
		if (entry->getProductionObject()) {
			row.set("unit", entry->getProductionObject()->getName().str());
		} else if (entry->getProductionUpgrade()) {
			row.set("upgrade", entry->getProductionUpgrade()->getUpgradeName().str());
		}
		row.set("percent", entry->getPercentComplete()).set("quantity", entry->getProductionQuantity())
			.set("remaining", entry->getProductionQuantityRemaining());
		Real visiblePercent = 0.0f;
		const Int remainingFrames = production->getRemainingProductionFrames(entry, &visiblePercent);
		row.set("remaining_frames", remainingFrames).set("display_percent", visiblePercent)
			.set("waiting_for_exit", remainingFrames < 0);
		queue.push(row);
	}
	return queue;
}

McpJson describeContain(const Object *object)
{
	const ContainModuleInterface *contain = object->getContain();
	if (contain == nullptr) {
		return McpJson();
	}
	McpJson ids = McpJson::makeArray();
	const ContainedItemsList *items = contain->getContainedItemsList();
	if (items) {
		for (ContainedItemsList::const_iterator it = items->begin(); it != items->end(); ++it) {
			ids.push((unsigned int)(*it)->getID());
		}
	}
	return McpJson::makeObject().set("count", contain->getContainCount()).set("max", contain->getContainMax()).set("ids", ids)
		.set("boarding_or_exiting", contain->hasObjectsWantingToEnterOrExit() != FALSE);
}

McpJson describeUpgrades(const Object *object)
{
	McpJson names = McpJson::makeArray();
	for (const UpgradeTemplate *upgrade = TheUpgradeCenter->firstUpgradeTemplate(); upgrade; upgrade = upgrade->friend_getNext()) {
		if (upgrade->getUpgradeType() == UPGRADE_TYPE_OBJECT && object->hasUpgrade(upgrade)) {
			names.push(upgrade->getUpgradeName().str());
		}
	}
	return names;
}

/// Stat modifiers that bonuses such as battle plans, upgrades and powers change.
McpJson describeBonuses(Object *object)
{
	McpJson result = McpJson::makeObject();
	result.set("weapon_bonus", gameMcpFlagNames(object->getWeaponBonusCondition()));
	result.set("weapon_set", gameMcpFlagNames(object->getWeaponSetFlags()));
	BodyModuleInterface *body = object->getBodyModule();
	if (body) {
		McpJson armorSet = McpJson::makeArray();
		for (Int i = 0; i < ARMORSET_COUNT; i++) {
			if (body->testArmorSetFlag((ArmorSetType)i)) {
				const char *name = ArmorSetFlags::getNameFromSingleBit(i);
				armorSet.push(name ? name : "?");
			}
		}
		result.set("armor_set", armorSet);
		result.set("armor_damage_scalar", body->getDamageScalar());
	}
	result.set("vision_range", object->getVisionRange()).set("shroud_clearing_range", object->getShroudClearingRange());
	std::vector<UnitRangeInfo> ranges;
	collectUnitRanges(object, ranges);
	McpJson rangeList = McpJson::makeArray();
	for (size_t i = 0; i < ranges.size(); ++i)
	{
		rangeList.push(McpJson::makeObject().set("name", ranges[i].name.str()).set("radius", ranges[i].radius).set("kind", ranges[i].kind));
	}
	result.set("information_ranges", rangeList);
	ConvertToHijackedVehicleCrateCollide *hijacker = ConvertToHijackedVehicleCrateCollide::find(object);
	if (hijacker)
	{
		result.set("capture_active", (bool)hijacker->isCapturing()).set("capture_target", (int)hijacker->getCaptureTarget());
	}
	result.set("attack_radius", getUnitAttackRadius(object));
	const AIUpdateInterface *ai = object->getAIUpdateInterface();
	if (ai) {
		result.set("speed_multiplier", ai->getSpeedMultiplier());
	}
	return result;
}

bool wants(const McpJson &sections, const char *name)
{
	if (!sections.isArray()) {
		return true;
	}
	for (size_t i = 0; i < sections.size(); i++) {
		if (_stricmp(sections.at(i).asString().c_str(), name) == 0) {
			return true;
		}
	}
	return false;
}

/// Everything about one object.
McpJson describeFull(Object *object, const McpJson &sections)
{
	McpJson result = describeBrief(object);
	result.set("team", object->getTeam() ? object->getTeam()->getName().str() : "");
	result.set("display_name", gameMcpUtf8(object->getTemplate()->getDisplayName()));
	result.set("status", gameMcpFlagNames(object->getStatusBits()));
	result.set("disabled", gameMcpFlagNames(object->getDisabledFlags()));
	if (wants(sections, "pathfind"))
	{
		const GeometryInfo &geometry = object->getGeometryInfo();
		PathfindCell *cell = TheAI->pathfinder()->getCell(LAYER_GROUND, object->getPosition());
		result.set("pathfind", McpJson::makeObject()
			.set("mobile", object->isMobile() != FALSE)
			.set("small", geometry.getIsSmall() != FALSE)
			.set("major", geometry.getMajorRadius())
			.set("minor", geometry.getMinorRadius())
			.set("height_above_terrain", object->getHeightAboveTerrain())
			.set("center_cell", cell ? (Int)cell->getType() : -1)
			.set("registered_at_center", cell && cell->isObstaclePresent(object->getID())));
	}
	if (wants(sections, "kindof")) {
		KindOfMaskType kindOf;
		for (Int i = 0; i < KINDOF_COUNT; i++) {
			if (object->isKindOf((KindOfType)i)) {
				kindOf.set(i);
			}
		}
		result.set("kindof", gameMcpFlagNames(kindOf));
	}
	const BodyModuleInterface *body = object->getBodyModule();
	if (body) {
		const Int state = (Int)body->getDamageState();
		result.set("damage_state", state >= 0 && state < (Int)ARRAY_SIZE(DAMAGE_STATE_NAMES) ? DAMAGE_STATE_NAMES[state] : "?");
	}
	result.set("veterancy", TheVeterancyNames[object->getVeterancyLevel()]);
	if (object->getExperienceTracker()) {
		result.set("experience", object->getExperienceTracker()->getCurrentExperience());
	}
	if (object->testStatus(OBJECT_STATUS_UNDER_CONSTRUCTION)) {
		result.set("construction_percent", object->getConstructionPercent());
	}
	if (object->getPhysics()) {
		result.set("velocity", gameMcpCoord(*object->getPhysics()->getVelocity()));
	}
	if (object->getDrawable() && wants(sections, "model")) {
		result.set("model_conditions", gameMcpFlagNames(object->getDrawable()->getModelConditionFlags()));
	}
	if (object->getDrawable() && wants(sections, "render"))
	{
		Drawable *draw = object->getDrawable();
		const Vector3 *tint = draw->getTintColor();
		const Vector3 *selection = draw->getSelectionColor();
		McpJson render = McpJson::makeObject().set("tinted", tint != NULL).set("selection_flash", selection != NULL);
		if (tint)
		{
			render.set("tint_r", tint->X).set("tint_g", tint->Y).set("tint_b", tint->Z);
		}
		if (selection)
		{
			render.set("flash_r", selection->X).set("flash_g", selection->Y).set("flash_b", selection->Z);
		}
		result.set("render", render);
	}
	if (wants(sections, "commands"))
	{
		McpJson commands = McpJson::makeArray();
		const CommandSet *set = TheControlBar->findCommandSet(object->getCommandSetString());
		for (Int i = 0; set && i < MAX_COMMANDS_PER_SET; ++i)
		{
			const CommandButton *button = set->getCommandButton(i);
			if (button)
			{
				commands.push(button->getName().str());
			}
		}
		result.set("commands", commands);
	}
	if (wants(sections, "ai")) {
		result.set("ai", describeAI(object));
	}
	if (wants(sections, "weapons")) {
		result.set("weapons", describeWeapons(object));
	}
	if (wants(sections, "upgrades")) {
		result.set("upgrades", describeUpgrades(object));
	}
	if (wants(sections, "bonuses")) {
		result.set("bonuses", describeBonuses(object));
	}
	if (wants(sections, "special_powers")) {
		result.set("special_powers", describeSpecialPowers(object));
	}
	if (wants(sections, "production")) {
		result.set("production", describeProduction(object));
	}
	if (wants(sections, "contain")) {
		result.set("contain", describeContain(object));
	}
	if (wants(sections, "effects"))
	{
		std::vector<UnitStatusInfo> effects;
		collectUnitStatuses(object, effects);
		McpJson list = McpJson::makeArray();
		for (size_t i = 0; i < effects.size(); ++i)
		{
			const UnitStatusInfo &effect = effects[i];
			list.push(McpJson::makeObject().set("key", effect.key.str()).set("name", effect.name.str())
				.set("disposition", effect.disposition).set("remaining_frames", effect.remainingFrames)
				.set("duration_frames", effect.durationFrames).set("stacks", effect.stacks)
				.set("icon_found", TheMappedImageCollection && TheMappedImageCollection->findImageByName(effect.icon))
				.set("icon", effect.icon.str()).set("detail", effect.detail.str()).set("level", effect.level));
		}
		result.set("effects", list);
		UnitActivityInfo activity;
		if (getUnitActivity(object, activity))
		{
			const Image *icon = getUnitActivityImage(object, activity);
			result.set("activity", McpJson::makeObject().set("label", activity.label)
				.set("progress", 1.0f - activity.remainingFraction()).set("remaining_fraction", activity.remainingFraction())
				.set("remaining_frames", activity.remainingFrames).set("duration_frames", activity.durationFrames)
				.set("power", activity.power->getName().str()).set("icon", icon ? icon->getName().str() : ""));
		}
	}
	if (wants(sections, "modules")) {
		result.set("modules", describeModules(object));
	}
	return result;
}

McpJson cmdList(const McpJson &args)
{
	gameMcpRequireGame();
	const Player *owner = args.has("player") ? gameMcpPlayerArg(args, "player") : nullptr;
	const std::string templateFilter = gameMcpArgString(args, "template", "");
	const std::string nameFilter = gameMcpArgString(args, "name", "");
	const Int kindOf = args.has("kindof") ? gameMcpRequireFlag<KindOfMaskType>(gameMcpArgString(args, "kindof"), "kindof") : -1;
	const Int status = args.has("status") ? gameMcpRequireFlag<ObjectStatusMaskType>(gameMcpArgString(args, "status"), "status") : -1;
	const bool includeDead = gameMcpArgBool(args, "include_dead", false);
	const Int limit = gameMcpArgInt(args, "limit", 200);
	const bool circle = args.has("radius");
	const bool rect = args.has("x0");
	Real cx = 0, cy = 0, radius = 0, x0 = 0, y0 = 0, x1 = 0, y1 = 0;
	if (circle) {
		cx = (Real)gameMcpArgNumber(args, "x");
		cy = (Real)gameMcpArgNumber(args, "y");
		radius = (Real)gameMcpArgNumber(args, "radius");
	} else if (rect) {
		x0 = (Real)gameMcpArgNumber(args, "x0");
		y0 = (Real)gameMcpArgNumber(args, "y0");
		x1 = (Real)gameMcpArgNumber(args, "x1");
		y1 = (Real)gameMcpArgNumber(args, "y1");
	}

	McpJson list = McpJson::makeArray();
	Int matched = 0;
	for (Object *object = TheGameLogic->getFirstObject(); object; object = object->getNextObject()) {
		if (!includeDead && object->isEffectivelyDead()) continue;
		if (owner && object->getControllingPlayer() != owner) continue;
		if (!gameMcpContainsNoCase(object->getTemplate()->getName().str(), templateFilter.c_str())) continue;
		if (!nameFilter.empty() && !gameMcpContainsNoCase(object->getName().str(), nameFilter.c_str())) continue;
		if (kindOf >= 0 && !object->isKindOf((KindOfType)kindOf)) continue;
		if (status >= 0 && !object->testStatus((ObjectStatusTypes)status)) continue;
		const Coord3D *pos = object->getPosition();
		if (circle && (pos->x - cx) * (pos->x - cx) + (pos->y - cy) * (pos->y - cy) > radius * radius) continue;
		if (rect && (pos->x < min(x0, x1) || pos->x > max(x0, x1) || pos->y < min(y0, y1) || pos->y > max(y0, y1))) continue;
		matched++;
		if ((Int)list.size() < limit) {
			list.push(describeBrief(object));
		}
	}
	return McpJson::makeObject().set("objects", list).set("matched", matched).set("frame", TheGameLogic->getFrame());
}

McpJson cmdGet(const McpJson &args)
{
	std::vector<Object *> objects;
	gameMcpRequireObjects(args, objects);
	McpJson list = McpJson::makeArray();
	for (size_t i = 0; i < objects.size(); i++) {
		list.push(describeFull(objects[i], args.get("sections")));
	}
	return McpJson::makeObject().set("objects", list).set("frame", TheGameLogic->getFrame());
}

McpJson cmdShortcutTimer(const McpJson &args)
{
	gameMcpRequireGame();
	if (!TheControlBar || !TheInGameUI || !TheGameLogic->isGamePaused() || TheGlobalData->m_headless)
	{
		gameMcpFail("use a paused private windowed instance for shortcut timer checks");
	}
	if (args.has("id"))
	{
		Object *object = gameMcpRequireObject(gameMcpArgInt(args, "id"));
		TheInGameUI->deselectAllDrawables();
		TheInGameUI->selectDrawable(object->getDrawable());
		TheControlBar->update();
	}
	else if (gameMcpArgBool(args, "clear", false))
	{
		TheInGameUI->deselectAllDrawables();
		TheControlBar->update();
	}
	const std::string name = gameMcpArgString(args, "name", "Nuke_SelectDeathHandFromShortcut");
	return TheControlBar->inspectUnitShortcutCountdown(name.c_str());
}

McpJson cmdOrderIcons(const McpJson &args)
{
	return inspectOrderIcons(gameMcpRequireObject(gameMcpArgInt(args, "id")));
}

McpJson cmdCommandButton(const McpJson &args)
{
	const std::string name = gameMcpArgString(args, "name", "");
	const CommandButton *button = TheControlBar ? TheControlBar->findCommandButton(name.c_str()) : nullptr;
	const Image *image = button ? button->getButtonImage() : nullptr;
	McpJson result = McpJson::makeObject().set("found", button != nullptr).set("image_found", image != nullptr);
	result.set("attack_quick_cast", TheGlobalData->m_attackQuickCast)
		.set("local_press_controls", TheGlobalData->m_smartAttackMove)
		.set("keyboard_overlay", TheGlobalData->m_keyboardOverlayEnabled);
	if (button)
	{
		result.set("text_label", button->getTextLabel().str())
			.set("description_label", button->getDescriptionLabel().str());
	}
	if (button && args.has("id"))
	{
		Object *obj = gameMcpRequireObject(gameMcpArgInt(args, "id"));
		result.set("countdown_seconds", TheControlBar->getCommandCountdownSeconds(button, obj))
			.set("timer_display_mode", TheGlobalData->m_buildTimerDisplayMode).set("frame", TheGameLogic->getFrame());
	}
	if (image)
	{
		result.set("image", image->getName().str()).set("texture", image->getFilename().str())
			.set("width", image->getImageWidth()).set("height", image->getImageHeight());
	}
	return result;
}

McpJson cmdTooltip(const McpJson &args)
{
	if (gameMcpArgBool(args, "promotions_probe", false))
	{
		gameMcpRequireGame();
		if (!TheControlBar || !TheGameLogic->isGamePaused() || TheGlobalData->m_headless)
		{
			gameMcpFail("use a paused private windowed instance for promotion UI checks");
		}
		if (gameMcpArgBool(args, "prepare_ui", false) && TheShell)
		{
			TheShell->hideShell();
			TheShell->hide(TRUE);
		}
		return TheControlBar->inspectLocalPromotionsTooltip(gameMcpArgInt(args, "slot", 0), gameMcpArgBool(args, "preview", false));
	}
	const CommandButton *command = TheControlBar ? TheControlBar->findCommandButton(gameMcpArgString(args, "name").c_str()) : nullptr;
	if (!command)
	{
		gameMcpFail("unknown command button");
	}
	Object *source = args.has("id") ? gameMcpRequireObject(gameMcpArgInt(args, "id")) : nullptr;
	if (gameMcpArgBool(args, "prepare_ui", false))
	{
		gameMcpRequireGame();
		if (!TheGameLogic->isGamePaused())
		{
			gameMcpFail("pause the private test instance before preparing its UI");
		}
		if (TheShell)
		{
			TheShell->hideShell();
			TheShell->hide(TRUE);
		}
	}
	McpJson result = TheControlBar->inspectLocalTooltip(command, source, gameMcpArgBool(args, "preview", false));
	if (gameMcpArgBool(args, "hover_probe", false))
	{
		result.set("hover_probe", TheControlBar->inspectLocalTooltipHover(command));
	}
	return result;
}


McpJson cmdTerrainProbe(const McpJson &args)
{
	gameMcpRequireGame();
	Region3D extent;
	TheTerrainLogic->getExtent(&extent);
	McpJson result = McpJson::makeObject().set("min_x", extent.lo.x).set("min_y", extent.lo.y)
		.set("max_x", extent.hi.x).set("max_y", extent.hi.y);
	McpJson heights = McpJson::makeArray();
	const Real spacing = __max(10.0f, (Real)gameMcpArgInt(args, "spacing", 100));
	for (Real y = extent.lo.y; y <= extent.hi.y; y += spacing)
	{
		McpJson row = McpJson::makeArray();
		for (Real x = extent.lo.x; x <= extent.hi.x; x += spacing)
		{
			row.push(TheTerrainLogic->getGroundHeight(x, y));
		}
		heights.push(row);
	}
	result.set("heights", heights);
	if (args.has("source") && args.has("target"))
	{
		Object *source = gameMcpRequireObject(gameMcpArgInt(args, "source"));
		Object *target = gameMcpRequireObject(gameMcpArgInt(args, "target"));
		const Weapon *weapon = source->getCurrentWeapon();
		result.set("clear_los", weapon && weapon->isClearGoalFiringLineOfSightTerrain(source, *source->getPosition(), target));
	}
	return result;
}

McpJson cmdOptionsPreview(const McpJson &args)
{
	gameMcpRequireGame();
	if (TheGlobalData->m_headless || !TheGameLogic->isGamePaused())
	{
		gameMcpFail("requires a paused private rendered test");
	}
	const std::string action = gameMcpArgString(args, "action", "open");
	if (action == "open")
	{
		WindowLayout *layout = TheShell->getOptionsLayout(TRUE);
		layout->runInit();
		layout->hide(FALSE);
		layout->bringForward();
	}
	const char *controlName = action == "game" ? "OptionsMenu.wnd:ButtonGameOptions" :
		action == "back" ? "OptionsMenu.wnd:ButtonGameOptionsAccept" :
		action == "accept" ? "OptionsMenu.wnd:ButtonAccept" : nullptr;
	if (controlName)
	{
		GameWindow *button = TheWindowManager->winGetWindowFromId(nullptr, TheNameKeyGenerator->nameToKey(controlName));
		if (!button)
		{
			gameMcpFail("options control is missing");
		}
		TheWindowManager->winSendSystemMsg(button->winGetParent(), GBM_SELECTED, (WindowMsgData)button, button->winGetWindowId());
	}
	GameWindow *check = TheWindowManager->winGetWindowFromId(nullptr, TheNameKeyGenerator->nameToKey("OptionsMenu.wnd:CheckAutoAttackInRange"));
	if (action == "toggle" && check)
	{
		GadgetCheckBoxSetChecked(check, !GadgetCheckBoxIsChecked(check));
	}
	McpJson result = McpJson::makeObject().set("control_exists", check != nullptr)
		.set("preference", TheGlobalData->m_autoAttackInRange);
	if (check)
	{
		result.set("checked", GadgetCheckBoxIsChecked(check));
	}
	return result;
}

McpJson cmdLocalInput(const McpJson &args)
{
	gameMcpRequireGame();
	const Bool liveTest = gameMcpArgBool(args, "live", false) && TheGameMcp->isSandbox() &&
		!TheGameLogic->isInMultiplayerGame();
	if (TheGlobalData->m_headless || (!TheGameLogic->isGamePaused() && !liveTest)
		|| (!TheInGameUI->isGameplayOverlayVisible()
			&& !(TheGameMcp->isSandbox() && !TheGameLogic->isInMultiplayerGame() &&
				(TheInGameUI->isQuitMenuVisible() || args.has("input_enabled")))))
	{
		gameMcpFail("requires a paused private rendered test");
	}
	ICoord2D screen;
	if (args.has("x"))
	{
		const Coord3D world = gameMcpArgPosition(args);
		if (!TheTacticalView->worldToScreen(&world, &screen))
		{
			gameMcpFail("point is outside test camera");
		}
	}
	else
	{
		screen.x = gameMcpArgInt(args, "screen_x", 100);
		screen.y = gameMcpArgInt(args, "screen_y", 100);
	}
	if (args.has("control_name"))
	{
		GameWindow *control = TheWindowManager->winGetWindowFromId(nullptr,
			TheNameKeyGenerator->nameToKey(gameMcpArgString(args, "control_name").c_str()));
		if (!control)
		{
			gameMcpFail("private test control not found");
		}
		Int width, height;
		control->winGetScreenPosition(&screen.x, &screen.y);
		control->winGetSize(&width, &height);
		screen.x += width / 2;
		screen.y += height / 2;
		if (gameMcpArgBool(args, "focus", false))
		{
			TheWindowManager->winSetFocus(control);
		}
	}
	if (args.has("focus_key"))
	{
		GameWindow *control = TheHotKeyManager->findHotKeyWindow(gameMcpArgString(args, "focus_key").c_str(), TRUE);
		if (!control)
		{
			control = TheHotKeyManager->findHotKeyWindow(gameMcpArgString(args, "focus_key").c_str(), FALSE);
		}
		if (!control)
		{
			gameMcpFail("private test hotkey control not found");
		}
		TheWindowManager->winSetFocus(control);
		if (args.has("button_key"))
		{
			TheWindowManager->winSendInputMsg(control, GWM_CHAR, gameMcpArgInt(args, "button_key"),
				gameMcpArgBool(args, "key_up", false) ? KEY_STATE_UP :
				(KEY_STATE_DOWN | (gameMcpArgBool(args, "repeat", false) ? KEY_STATE_AUTOREPEAT : 0)));
		}
	}
	if (gameMcpArgBool(args, "move", false))
	{
		GameMessage *message = TheMessageStream->appendMessage(GameMessage::MSG_RAW_MOUSE_POSITION);
		message->appendPixelArgument(screen);
		message->appendIntegerArgument(0);
		message->appendIntegerArgument(timeGetTime());
	}
	// Only this process's input snapshot changes; the OS cursor is untouched.
	const_cast<MouseIO *>(TheMouse->getMouseStatus())->pos = screen;
	Bool executed = FALSE;
	if (args.has("device_events"))
	{
		if (!TheGameMcp->isSandbox() || TheGameLogic->isInMultiplayerGame())
		{
			gameMcpFail("device input requires a private sandbox");
		}
		const McpJson &events = args.get("device_events");
		if (!events.isArray() || events.size() > 4096)
		{
			gameMcpFail("invalid device event batch");
		}
		for (size_t i = 0; i < events.size(); ++i)
		{
			const McpJson &event = events.at(i);
			const std::string kind = gameMcpArgString(event, "kind");
			UINT type = kind == "move" ? WM_MOUSEMOVE :
				kind == "down" ? WM_LBUTTONDOWN : kind == "up" ? WM_LBUTTONUP :
				kind == "double" ? WM_LBUTTONDBLCLK : 0;
			if (!type)
			{
				gameMcpFail("invalid device event kind");
			}
			const Int x = gameMcpArgInt(event, "x", screen.x);
			const Int y = gameMcpArgInt(event, "y", screen.y);
			SendMessage(ApplicationHWnd, type, 0, MAKELPARAM(x, y));
		}
		executed = TRUE;
	}
	if (args.has("input_enabled") && TheGameMcp->isSandbox() && !TheGameLogic->isInMultiplayerGame())
	{
		TheInGameUI->setInputEnabled(gameMcpArgBool(args, "input_enabled", true));
	}
	if (args.has("app_active") && TheGameMcp->isSandbox() && !TheGameLogic->isInMultiplayerGame())
	{
		TheGameEngine->setIsActive(gameMcpArgBool(args, "app_active", true));
	}
	if (gameMcpArgBool(args, "menu", false) && TheGameMcp->isSandbox() && !TheGameLogic->isInMultiplayerGame())
	{
		TheMessageStream->appendMessage(GameMessage::MSG_META_OPTIONS);
	}
	if (gameMcpArgBool(args, "toggle_hold_fire", false))
	{
		TheMessageStream->appendMessage(GameMessage::MSG_TOGGLE_HOLD_FIRE);
	}
	if (args.has("auto_attack"))
	{
		TheWritableGlobalData->m_autoAttackInRange = gameMcpArgBool(args, "auto_attack", true);
		GameMessage *message = TheMessageStream->appendMessage(GameMessage::MSG_SET_AUTO_ATTACK_IN_RANGE);
		message->appendBooleanArgument(TheGlobalData->m_autoAttackInRange);
	}
	if (args.has("cast_mode"))
	{
		TheWritableGlobalData->m_castMode = gameMcpArgInt(args, "cast_mode");
	}
	if (gameMcpArgBool(args, "cancel", false))
	{
		TheInGameUI->cancelQueuedQuickCast();
		TheInGameUI->setGUICommand(nullptr);
	}
	if (args.has("right_down") || args.has("right_up") || args.has("left_down") || args.has("left_up"))
	{
		const GameMessage::Type type = args.has("right_down") ? GameMessage::MSG_RAW_MOUSE_RIGHT_BUTTON_DOWN :
			args.has("right_up") ? GameMessage::MSG_RAW_MOUSE_RIGHT_BUTTON_UP :
			args.has("left_down") ? GameMessage::MSG_RAW_MOUSE_LEFT_BUTTON_DOWN : GameMessage::MSG_RAW_MOUSE_LEFT_BUTTON_UP;
		GameMessage *message = TheMessageStream->appendMessage(type);
		message->appendPixelArgument(screen);
		message->appendIntegerArgument(0);
		message->appendIntegerArgument(timeGetTime());
		executed = TRUE;
	}
	if (args.has("raw_key"))
	{
		const Bool up = gameMcpArgBool(args, "key_up", false);
		const Int key = gameMcpArgInt(args, "raw_key");
		if (key <= KEY_NONE || key >= KEY_COUNT)
		{
			gameMcpFail("invalid private test key");
		}
		TheKeyboard->setTestKeyState((KeyDefType)key, !up);
		TheKeyboard->translateKey((WideChar)key);
		GameMessage *message = TheMessageStream->appendMessage(up ? GameMessage::MSG_RAW_KEY_UP : GameMessage::MSG_RAW_KEY_DOWN);
		message->appendIntegerArgument(gameMcpArgInt(args, "raw_key"));
		message->appendIntegerArgument((up ? KEY_STATE_UP : KEY_STATE_DOWN) | TheKeyboard->getModifierFlags());
		executed = TRUE;
	}
	else if (args.has("key"))
	{
		const AsciiString key = gameMcpArgString(args, "key").c_str();
		if (gameMcpArgBool(args, "button", false))
		{
			GameWindow *button = TheHotKeyManager->findHotKeyWindow(key, TRUE);
			if (!button)
			{
				button = TheHotKeyManager->findHotKeyWindow(key, FALSE);
			}
			if (button && BitIsSet(button->winGetStatus(), WIN_STATUS_ENABLED))
			{
				TheWindowManager->winSendSystemMsg(button->winGetParent(), GBM_SELECTED, (WindowMsgData)button, button->winGetWindowId());
				executed = TRUE;
			}
		}
		else
		{
			executed = TheHotKeyManager->executeHotKey(key);
		}
	}
	if (gameMcpArgBool(args, "click", false))
	{
		IRegion2D region;
		region.lo = region.hi = screen;
		GameMessage *message = TheMessageStream->appendMessage(GameMessage::MSG_MOUSE_LEFT_CLICK);
		message->appendPixelRegionArgument(region);
	}
	const CommandButton *command = TheInGameUI->getGUICommand();
	Drawable *picked = TheTacticalView->pickDrawable(&screen, FALSE, PICK_TYPE_SELECTABLE);
	Object *target = picked ? picked->getObject() : nullptr;
	McpJson result = McpJson::makeObject().set("executed", executed).set("screen_x", screen.x).set("screen_y", screen.y)
		.set("app_active", TheGameEngine->isActive())
		.set("cursor", TheMouse->m_cursorInfo[TheMouse->getMouseCursor()].cursorName.str())
		.set("armed", command ? command->getName().str() : "").set("picked", target ? (int)target->getID() : 0)
		.set("left_button_state", (Int)TheMouse->getMouseStatus()->leftState)
		.set("selecting", TheInGameUI->isSelecting())
		.set("guard_key_down", TheKeyboard->isKeyDown(KEY_G))
		.set("alternate_mouse", TheGlobalData->m_useAlternateMouse)
		.set("auto_attack", ThePlayerList->getLocalPlayer()->isAutoAttackInRangeEnabled());
	McpJson selection = McpJson::makeArray();
	const DrawableList *selected = TheInGameUI->getAllSelectedDrawables();
	for (DrawableListCIt it = selected->begin(); it != selected->end(); ++it)
	{
		Object *unit = (*it)->getObject();
		if (unit)
		{
			selection.push(McpJson::makeObject().set("id", (int)unit->getID()).set("enter", target && TheActionManager->canEnterObject(unit, target, CMD_FROM_PLAYER, CHECK_CAPACITY)));
		}
	}
	if (args.has("run_frames") && TheGameMcp->isSandbox() && !TheGameLogic->isInMultiplayerGame())
	{
		const Int frames = gameMcpArgInt(args, "run_frames", 1);
		if (frames < 1 || frames > 300)
		{
			gameMcpFail("run_frames must be between 1 and 300");
		}
		TheGameLogic->setGamePaused(FALSE, FALSE, FALSE);
		TheGameLogic->setGamePausedInFrame(TheGameLogic->getFrame() + frames, FALSE);
	}
	return result.set("selected", selection);

}

McpJson cmdRanges(const McpJson &args)
{
	gameMcpRequireGame();
	if (!TheInGameUI || TheGlobalData->m_headless || !TheGameLogic->isGamePaused())
	{
		gameMcpFail("use a paused private windowed instance");
	}
	if (args.has("hover"))
	{
		setRangePreviewHover(TheControlBar->findCommandButton(gameMcpArgString(args, "hover").c_str()));
	}
	if (args.has("worker_counter_style"))
	{
		setWorkerCounterPreview(gameMcpArgInt(args, "worker_counter_style", 0));
	}
	if (args.has("target"))
	{
		const CommandButton *command = TheControlBar->findCommandButton(gameMcpArgString(args, "target").c_str());
		const Coord3D position = gameMcpArgPosition(args);
		TheInGameUI->previewAbilityRadius(command, position, gameMcpArgBool(args, "confirm", false));
	}
	McpJson result = inspectRangePresentation();
	result.set("target_radius", TheInGameUI->inspectAbilityRadius());
	const CommandButton *armed = TheInGameUI->getGUICommand();
	result.set("armed", armed ? armed->getName().str() : "");
	const ThingTemplate *placement = TheInGameUI->getPendingPlaceType();
	result.set("placement", placement ? placement->getName().str() : "");
	result.set("placement_anchored", TheInGameUI->isPlacementAnchored());
	result.set("placement_angle", TheInGameUI->getPlacementAngle());
	if (placement)
	{
		std::vector<UnitRangeInfo> ranges;
		collectTemplateRanges(placement, ranges, nullptr, ThePlayerList->getLocalPlayer());
		McpJson radii = McpJson::makeArray();
		for (size_t i = 0; i < ranges.size(); ++i)
		{
			radii.push(ranges[i].radius);
		}
		result.set("placement_radii", radii);
	}
	result.set("cursor", (Int)TheMouse->getMouseCursor());
	result.set("attack_cursor", (Int)Mouse::ATTACKMOVETO);
	result.set("key_c", (Int)KEY_C);
	result.set("attack_quick_cast", TheGlobalData->m_attackQuickCast);
	return result;
}

McpJson cmdCameoLayout(const McpJson &args)
{
	gameMcpRequireGame();
	if (!TheGameLogic->isGamePaused())
	{
		gameMcpFail("Use a paused private test instance");
	}
	if (args.has("smart_selection"))
	{
		TheWritableGlobalData->m_smartSelection = gameMcpArgBool(args, "smart_selection", true);
	}
	if (gameMcpArgBool(args, "tab", false))
	{
		TheControlBar->smartSelectionCycle(1);
	}
	return TheControlBar->inspectCameoLayout();
}

McpJson cmdRoutePreview(const McpJson &args)
{
	gameMcpRequireGame();
	if (!TheInGameUI || TheGlobalData->m_headless || !TheGameLogic->isGamePaused())
	{
		gameMcpFail("use a paused private windowed instance for route previews");
	}
	if (args.has("ids"))
	{
		std::vector<Object *> objects;
		gameMcpRequireObjects(args, objects);
		TheInGameUI->deselectAllDrawables();
		for (size_t i = 0; i < objects.size(); ++i)
		{
			TheInGameUI->selectDrawable(objects[i]->getDrawable());
		}
		GameMessage *selection = TheMessageStream->appendMessage(GameMessage::MSG_CREATE_SELECTED_GROUP_NO_SOUND);
		selection->appendBooleanArgument(TRUE);
		for (size_t i = 0; i < objects.size(); ++i)
		{
			selection->appendObjectIDArgument(objects[i]->getID());
		}
		TheControlBar->update();
	}
	Int style, segments, flags;
	Bool alt;
	inspectRoutePreview(style, alt, segments, flags);
	if (args.has("style") || args.has("alt"))
	{
		style = gameMcpArgInt(args, "style", style);
		alt = gameMcpArgBool(args, "alt", alt);
		if (style < 0 || style > 3)
		{
			gameMcpFail("style must be 0 (current) or 1 through 3 (preview)");
		}
		setRoutePreview(style, alt);
	}
	return McpJson::makeObject().set("style", style).set("alt_preview", alt)
		.set("segments", segments).set("flags", flags)
		.set("overlay_visible", TheInGameUI->isGameplayOverlayVisible());
}

McpJson cmdOrderFeedback(const McpJson &args)
{
	gameMcpRequireGame();
	if (!TheInGameUI || TheGlobalData->m_headless || !TheGameLogic->isGamePaused())
	{
		gameMcpFail("use a paused private windowed instance for feedback checks");
	}
	if (args.has("kind"))
	{
		Coord3D position = {(Real)gameMcpArgNumber(args, "x", 0), (Real)gameMcpArgNumber(args, "y", 0), 0};
		if (args.has("screen_x"))
		{
			ICoord2D pixel = {gameMcpArgInt(args, "screen_x"), gameMcpArgInt(args, "screen_y")};
			if (!TheTacticalView->screenToTerrain(&pixel, &position))
			{
				gameMcpFail("screen position is outside the terrain");
			}
		}
		else
		{
			position.z = TheTerrainLogic->getGroundHeight(position.x, position.y);
		}
		TheInGameUI->previewOrderFeedback(gameMcpArgInt(args, "kind"), position, gameMcpArgBool(args, "targeting", false));
	}
	Real age = 0, angle = 0;
	Int visible = 0;
	Bool guard = false;
	TheInGameUI->inspectOrderFeedback(age, angle, visible, guard);
	return McpJson::makeObject().set("age", age).set("angle", angle).set("visible", visible).set("guard", guard);
}

McpJson cmdCursor(const McpJson &args)
{
	// Headless startup skips cursor metadata.
	if (TheMouse && TheGlobalData->m_headless)
	{
		TheMouse->Mouse::parseIni();
	}
	const std::string name = gameMcpArgString(args, "name", "");
	const Int index = TheMouse ? TheMouse->getCursorIndex(name.c_str()) : Mouse::INVALID_MOUSE_CURSOR;
	if (index == Mouse::INVALID_MOUSE_CURSOR)
	{
		return McpJson::makeObject().set("found", false);
	}
	const CursorInfo &cursor = TheMouse->m_cursorInfo[index];
	const Image *image = TheMappedImageCollection->findImageByName(cursor.imageName);
	return McpJson::makeObject().set("found", true)
		.set("texture", cursor.textureName.str()).set("image", cursor.imageName.str())
		.set("image_found", image != nullptr).set("frames", cursor.numFrames).set("fps", cursor.fps)
		.set("hotspot_x", cursor.hotSpotPosition.x).set("hotspot_y", cursor.hotSpotPosition.y);
}

McpJson cmdConstruction(const McpJson &args)
{
	gameMcpRequireGame();
	if (args.has("preview"))
	{
		if (TheGlobalData->m_headless || !TheGameLogic->isGamePaused())
		{
			gameMcpFail("preview requires a paused rendered test");
		}
		constructionTimerPreview() = gameMcpArgBool(args, "preview", false);
	}
	std::vector<Object *> objects;
	gameMcpRequireObjects(args, objects);
	McpJson result = McpJson::makeArray();
	for (size_t i = 0; i < objects.size(); ++i)
	{
		Object *object = objects[i];
		McpJson row = McpJson::makeObject().set("id", (int)object->getID())
			.set("percent", object->getConstructionPercent())
			.set("seconds", constructionSecondsRemaining(object));
		if (args.has("template"))
		{
			const ThingTemplate *what = gameMcpRequireTemplate(gameMcpArgString(args, "template"));
			const Coord3D point = gameMcpArgPosition(args);
			row.set("can_make", (int)TheBuildAssistant->canMakeUnit(object, what));
			row.set("command_set", object->getCommandSetString().str());
			row.set("legal_location", (int)TheBuildAssistant->isLocationLegalToBuild(&point, what, 0,
				BuildAssistant::TERRAIN_RESTRICTIONS | BuildAssistant::CLEAR_PATH |
				BuildAssistant::NO_OBJECT_OVERLAP | BuildAssistant::SHROUD_REVEALED, object, nullptr));
		}
		result.push(row);
	}
	return result;
}

McpJson cmdStatusCatalog(const McpJson &args)
{
	std::vector<UnitStatusInfo> entries;
	collectStatusCatalog(entries);
	McpJson result = McpJson::makeArray();
	for (size_t i = 0; i < entries.size(); ++i)
	{
		const UnitStatusInfo &entry = entries[i];
		const Image *image = TheMappedImageCollection ? TheMappedImageCollection->findImageByName(entry.icon) : nullptr;
		result.push(McpJson::makeObject().set("key", entry.key.str()).set("name", entry.name.str())
			.set("icon", entry.icon.str()).set("icon_found", image != nullptr)
			.set("width", image ? image->getImageWidth() : 0).set("height", image ? image->getImageHeight() : 0));
	}
	return result;
}

McpJson cmdTemplates(const McpJson &args)
{
	const std::string contains = gameMcpArgString(args, "contains", "");
	const std::string side = gameMcpArgString(args, "side", "");
	const Int kindOf = args.has("kindof") ? gameMcpRequireFlag<KindOfMaskType>(gameMcpArgString(args, "kindof"), "kindof") : -1;
	const Int limit = gameMcpArgInt(args, "limit", 300);
	McpJson list = McpJson::makeArray();
	Int matched = 0;
	for (const ThingTemplate *tmpl = TheThingFactory->firstTemplate(); tmpl; tmpl = tmpl->friend_getNextTemplate()) {
		if (!gameMcpContainsNoCase(tmpl->getName().str(), contains.c_str())) continue;
		if (!side.empty() && _stricmp(tmpl->getDefaultOwningSide().str(), side.c_str()) != 0) continue;
		if (kindOf >= 0 && !tmpl->isKindOf((KindOfType)kindOf)) continue;
		matched++;
		if ((Int)list.size() < limit) {
			const Image *portrait = tmpl->getSelectedPortraitImage();
			const Image *minimap = getMinimapTemplateImage(tmpl);
			list.push(McpJson::makeObject().set("name", tmpl->getName().str()).set("side", tmpl->getDefaultOwningSide().str())
				.set("portrait", portrait ? portrait->getName().str() : "")
				.set("minimap", minimap ? minimap->getName().str() : "")
				.set("minimap_symbol", "")
				.set("cost", tmpl->friend_getBuildCost()).set("build_seconds", tmpl->friend_getBuildTime()));
		}
	}
	return McpJson::makeObject().set("templates", list).set("matched", matched);
}

} // namespace

void gameMcpRegisterObjectCommands()
{
	gameMcpRegisterCommand("ui.cameo_layout", cmdCameoLayout, "{tab?} Inspect selection layout and production queue in a paused test.");
	gameMcpRegisterCommand("ui.construction", cmdConstruction, "{ids, preview?} Reads actual build progress and optional paused Alt timer preview.");
	gameMcpRegisterCommand("ui.tooltip", cmdTooltip, "{name, id?, preview=false, hover_probe=false, prepare_ui=false, promotions_probe=false, slot=0} Reads compact-card metrics; optionally previews the card for 15 seconds in this test instance.");
	gameMcpRegisterCommand("ui.shortcut_timer", cmdShortcutTimer, "{name?, id?, clear?} Inspects a unit shortcut reload in a paused test instance.");
	gameMcpRegisterCommand("ui.command_button", cmdCommandButton, "{name} Inspects a loaded command button and its mapped image without changing the UI.");
	gameMcpRegisterCommand("ui.order_icons", cmdOrderIcons, "{id} Reads the exact active and queued command icons.");
	gameMcpRegisterCommand("ui.status_catalog", cmdStatusCatalog, "Inspects all named status pictures without changing the game.");
	gameMcpRegisterCommand("ui.order_feedback", cmdOrderFeedback, "{kind?:0 move/1 attack/2 guard, x?,y?,targeting?} Private client-only feedback preview and render state.");
	gameMcpRegisterCommand("world.terrain", cmdTerrainProbe, "{spacing?, source?,target?} Read-only terrain heights and weapon firing line.");
	gameMcpRegisterCommand("ui.options_preview", cmdOptionsPreview, "Opens Options in a private paused test.");
	gameMcpRegisterCommand("ui.local_input", cmdLocalInput, "{key?,click?,cast_mode?,x?,y?,screen_x?,screen_y?} Private process input test; never moves the OS cursor.");
	gameMcpRegisterCommand("ui.ranges", cmdRanges, "{hover?, target?, x?, y?, confirm?} Paused private range and effect presentation probe.");
	gameMcpRegisterCommand("ui.route_preview", cmdRoutePreview, "{style?:0..3, alt?:bool, ids?:[]} Paused private route presentation and last render counts.");
	gameMcpRegisterCommand("ui.cursor", cmdCursor, "{name} Inspects a loaded mouse cursor without changing the UI.");
	gameMcpRegisterCommand("objects.list", cmdList,
		"{player?, template?, name?, kindof?, status?, x,y,radius | x0,y0,x1,y1, include_dead?, limit=200} "
		"Objects in the game: id, template, owner, position, angle (degrees), health.");
	gameMcpRegisterCommand("objects.get", cmdGet,
		"{ids | id, sections?} Everything about objects: status, disabled, kindof, veterancy, ai, weapons, upgrades, bonuses, "
		"special_powers, production, contain, modules, model, render (sections limits the optional parts).");
	gameMcpRegisterCommand("objects.templates", cmdTemplates, "{contains?, side?, kindof?, limit=300} Object templates that can be spawned.");
}

#endif // RTS_GAME_MCP
