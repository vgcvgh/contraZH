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

// GameMcpCmdOrders.cpp
// Order commands of the MCP bridge. Orders go to the logic as the player's own command messages
// would, so they are carried out on the next logic frame, recorded in the replay and checked like
// the player's clicks. They work for the units of any player.

#include "PreRTS.h"	// This must go first in EVERY cpp file in the GameEngine

#ifdef RTS_GAME_MCP

#include "GameMcpCommands.h"

#include "Common/MessageStream.h"
#include "Common/GlobalData.h"
#include "Common/OptionPreferences.h"
#include "Common/Player.h"
#include "Common/Science.h"
#include "Common/SpecialPower.h"
#include "Common/ThingTemplate.h"
#include "Common/Upgrade.h"
#include "GameClient/ControlBar.h"
#include "GameClient/RallyPreviewNetwork.h"
#include "GameLogic/GameLogic.h"
#include "GameLogic/Module/ProductionUpdate.h"
#include "GameLogic/Object.h"
#include "GameLogic/Module/AIUpdate.h"
#include "GameLogic/Module/UpdateModule.h"
#include "Common/TunnelTracker.h"
#include "GameLogic/Module/ContainModule.h"
#include "GameLogic/PlayerOrder.h"

namespace
{

GameMessage *appendOrder(GameMessage::Type type, const Player *player, Bool queue = FALSE)
{
	const Bool wrap = queue && PlayerOrder::supports(type);
	GameMessage *msg = newInstance(GameMessage)(wrap ? GameMessage::MSG_QUEUE_PLAYER_ORDER : type);
	if (wrap)
	{
		msg->appendIntegerArgument((Int)type);
	}
	msg->friend_setPlayerIndex(player->getPlayerIndex());
	TheCommandList->appendMessage(msg);
	return msg;
}

/// Makes the objects the selection of their owner, which the order that follows applies to.
Player *selectObjects(const std::vector<Object *> &objects)
{
	Player *owner = objects[0]->getControllingPlayer();
	if (owner == nullptr) {
		gameMcpFail("object %u has no owner", (unsigned int)objects[0]->getID());
	}
	for (size_t i = 1; i < objects.size(); i++) {
		if (objects[i]->getControllingPlayer() != owner) {
			gameMcpFail("all objects of one order must belong to one player (%u belongs to %s, %u to %s)",
				(unsigned int)objects[0]->getID(), gameMcpPlayerName(owner).c_str(),
				(unsigned int)objects[i]->getID(), gameMcpPlayerName(objects[i]->getControllingPlayer()).c_str());
		}
	}
	GameMessage *msg = appendOrder(GameMessage::MSG_CREATE_SELECTED_GROUP_NO_SOUND, owner);
	msg->appendBooleanArgument(TRUE);
	for (size_t i = 0; i < objects.size(); i++) {
		msg->appendObjectIDArgument(objects[i]->getID());
	}
	return owner;
}

Player *selectOne(Object *object)
{
	std::vector<Object *> objects(1, object);
	return selectObjects(objects);
}

McpJson queued(const std::vector<Object *> &objects)
{
	McpJson ids = McpJson::makeArray();
	for (size_t i = 0; i < objects.size(); i++) {
		ids.push((unsigned int)objects[i]->getID());
	}
	return McpJson::makeObject().set("queued", true).set("ids", ids).set("frame", TheGameLogic->getFrame())
		.set("note", "carried out on the next logic frame (step or resume a paused game)");
}

McpJson cmdMove(const McpJson &args)
{
	std::vector<Object *> objects;
	gameMcpRequireObjects(args, objects);
	const Coord3D pos = gameMcpArgPosition(args);
	Player *owner = selectObjects(objects);
	const bool attackMove = gameMcpArgBool(args, "attack_move", false);
	GameMessage::Type type = attackMove ? GameMessage::MSG_DO_ATTACKMOVETO : GameMessage::MSG_DO_MOVETO;
	if (gameMcpArgBool(args, "reverse", false))
	{
		type = GameMessage::MSG_DO_REVERSE_MOVETO;
	}
	GameMessage *msg = appendOrder(type, owner, gameMcpArgBool(args, "queue", false));
	msg->appendLocationArgument(pos);
	if (type == GameMessage::MSG_DO_ATTACKMOVETO)
	{
		msg->appendBooleanArgument(gameMcpArgBool(args, "smart", TheGlobalData->m_attackMode == AttackMode_Smart));
		if (args.has("target"))
		{
			msg->appendObjectIDArgument(gameMcpRequireObject(gameMcpArgInt(args, "target"))->getID());
		}
	}
	return queued(objects);
}

McpJson cmdAttack(const McpJson &args)
{
	std::vector<Object *> objects;
	gameMcpRequireObjects(args, objects);
	if (args.has("target")) {
		Object *target = gameMcpRequireObject(gameMcpArgInt(args, "target"));
		Player *owner = selectObjects(objects);
		const bool force = gameMcpArgBool(args, "force", false);
		GameMessage *msg = appendOrder(force ? GameMessage::MSG_DO_FORCE_ATTACK_OBJECT : GameMessage::MSG_DO_ATTACK_OBJECT, owner, gameMcpArgBool(args, "queue", false));
		msg->appendObjectIDArgument(target->getID());
	} else {
		const Coord3D pos = gameMcpArgPosition(args);
		Player *owner = selectObjects(objects);
		GameMessage *msg = appendOrder(GameMessage::MSG_DO_FORCE_ATTACK_GROUND, owner, gameMcpArgBool(args, "queue", false));
		msg->appendLocationArgument(pos);
	}
	return queued(objects);
}

McpJson cmdDock(const McpJson &args)
{
	std::vector<Object *> objects;
	gameMcpRequireObjects(args, objects);
	Object *target = gameMcpRequireObject(gameMcpArgInt(args, "target"));
	GameMessage *msg = appendOrder(GameMessage::MSG_DOCK, selectObjects(objects), gameMcpArgBool(args, "queue", false));
	msg->appendObjectIDArgument(target->getID());
	return queued(objects);
}

McpJson cmdStop(const McpJson &args)
{
	std::vector<Object *> objects;
	gameMcpRequireObjects(args, objects);
	appendOrder(GameMessage::MSG_DO_STOP, selectObjects(objects));
	return queued(objects);
}

McpJson cmdHoldFire(const McpJson &args)
{
	std::vector<Object *> objects;
	gameMcpRequireObjects(args, objects);
	appendOrder(GameMessage::MSG_TOGGLE_HOLD_FIRE, selectObjects(objects));
	return queued(objects);
}

McpJson cmdGuard(const McpJson &args)
{
	std::vector<Object *> objects;
	gameMcpRequireObjects(args, objects);
	const Int mode = gameMcpArgInt(args, "mode", GUARDMODE_NORMAL);
	if (args.has("target")) {
		Object *target = gameMcpRequireObject(gameMcpArgInt(args, "target"));
		GameMessage *msg = appendOrder(GameMessage::MSG_DO_GUARD_OBJECT, selectObjects(objects), gameMcpArgBool(args, "queue", false));
		msg->appendObjectIDArgument(target->getID());
		msg->appendIntegerArgument(mode);
	} else {
		const Coord3D pos = gameMcpArgPosition(args);
		GameMessage *msg = appendOrder(GameMessage::MSG_DO_GUARD_POSITION, selectObjects(objects), gameMcpArgBool(args, "queue", false));
		msg->appendLocationArgument(pos);
		msg->appendIntegerArgument(mode);
	}
	return queued(objects);
}

McpJson cmdSell(const McpJson &args)
{
	std::vector<Object *> objects;
	gameMcpRequireObjects(args, objects);
	appendOrder(GameMessage::MSG_SELL, selectObjects(objects));
	return queued(objects);
}

McpJson cmdBuild(const McpJson &args)
{
	Object *dozer = gameMcpRequireObject(gameMcpArgInt(args, "dozer"));
	const ThingTemplate *tmpl = gameMcpRequireTemplate(gameMcpArgString(args, "template"));
	const Coord3D pos = gameMcpArgPosition(args);
	const Real angle = (Real)(gameMcpArgNumber(args, "angle", 0) * PI / 180.0);
	GameMessage *msg = appendOrder(GameMessage::MSG_DOZER_CONSTRUCT, selectOne(dozer), gameMcpArgBool(args, "queue", false));
	msg->appendIntegerArgument(tmpl->getTemplateID());
	msg->appendLocationArgument(pos);
	msg->appendRealArgument(angle);
	return queued(std::vector<Object *>(1, dozer));
}

McpJson cmdProduce(const McpJson &args)
{
	Object *factory = gameMcpRequireObject(gameMcpArgInt(args, "factory"));
	const ThingTemplate *tmpl = gameMcpRequireTemplate(gameMcpArgString(args, "template"));
	ProductionUpdateInterface *production = factory->getProductionUpdateInterface();
	if (production == nullptr) {
		gameMcpFail("object %u (%s) cannot produce anything", (unsigned int)factory->getID(), factory->getTemplate()->getName().str());
	}
	const Int count = gameMcpArgInt(args, "count", 1);
	Player *owner = selectOne(factory);
	for (Int i = 0; i < count; i++) {
		GameMessage *msg = appendOrder(GameMessage::MSG_QUEUE_UNIT_CREATE, owner);
		msg->appendIntegerArgument(tmpl->getTemplateID());
		msg->appendObjectIDArgument(factory->getID());
		msg->appendIntegerArgument(production->requestUniqueUnitID());
	}
	return queued(std::vector<Object *>(1, factory));
}

McpJson cmdUpgrade(const McpJson &args)
{
	Object *object = gameMcpRequireObject(gameMcpArgInt(args, "id"));
	const std::string name = gameMcpArgString(args, "upgrade");
	const UpgradeTemplate *upgrade = TheUpgradeCenter->findUpgrade(name.c_str());
	if (upgrade == nullptr) {
		gameMcpFail("unknown upgrade '%s'", name.c_str());
	}
	GameMessage *msg = appendOrder(GameMessage::MSG_QUEUE_UPGRADE, selectOne(object));
	msg->appendObjectIDArgument(object->getID());
	msg->appendIntegerArgument(upgrade->getUpgradeNameKey());
	return queued(std::vector<Object *>(1, object));
}

McpJson cmdSpecialPower(const McpJson &args)
{
	Object *source = gameMcpRequireObject(gameMcpArgInt(args, "id"));
	const SpecialPowerTemplate *power = nullptr;
	UnsignedInt options = (UnsignedInt)gameMcpArgInt(args, "options", 0);
	if (args.has("button")) {
		// A command button carries the power and the options the UI would send.
		const std::string buttonName = gameMcpArgString(args, "button");
		const CommandButton *button = TheControlBar ? TheControlBar->findCommandButton(buttonName.c_str()) : nullptr;
		if (button == nullptr || button->getSpecialPowerTemplate() == nullptr) {
			gameMcpFail("no command button '%s' with a special power", buttonName.c_str());
		}
		power = button->getSpecialPowerTemplate();
		if (!args.has("options")) {
			options = button->getOptions();
		}
	} else {
		const std::string name = gameMcpArgString(args, "power");
		power = TheSpecialPowerStore->findSpecialPowerTemplate(name.c_str());
		if (power == nullptr) {
			gameMcpFail("unknown special power '%s' (see objects.get section special_powers)", name.c_str());
		}
	}

	Player *owner = selectOne(source);
	const ObjectID sourceID = gameMcpArgBool(args, "selection_source", false) ? INVALID_ID : source->getID();
	if (args.has("target")) {
		Object *target = gameMcpRequireObject(gameMcpArgInt(args, "target"));
		GameMessage *msg = appendOrder(GameMessage::MSG_DO_SPECIAL_POWER_AT_OBJECT, owner, gameMcpArgBool(args, "queue", false));
		msg->appendIntegerArgument(power->getID());
		msg->appendObjectIDArgument(target->getID());
		msg->appendIntegerArgument(options);
		msg->appendObjectIDArgument(sourceID);
	} else if (args.has("x")) {
		const Coord3D pos = gameMcpArgPosition(args);
		GameMessage *msg = appendOrder(GameMessage::MSG_DO_SPECIAL_POWER_AT_LOCATION, owner, gameMcpArgBool(args, "queue", false));
		msg->appendIntegerArgument(power->getID());
		msg->appendLocationArgument(pos);
		msg->appendRealArgument((Real)(gameMcpArgNumber(args, "angle", 0) * PI / 180.0));
		msg->appendObjectIDArgument(INVALID_ID);
		msg->appendIntegerArgument(options);
		msg->appendObjectIDArgument(sourceID);
	} else {
		GameMessage *msg = appendOrder(GameMessage::MSG_DO_SPECIAL_POWER, owner, gameMcpArgBool(args, "queue", false));
		msg->appendIntegerArgument(power->getID());
		msg->appendIntegerArgument(options);
		msg->appendObjectIDArgument(sourceID);
	}
	return queued(std::vector<Object *>(1, source));
}

McpJson cmdWeapon(const McpJson &args)
{
	std::vector<Object *> objects;
	gameMcpRequireObjects(args, objects);
	Int slot = gameMcpArgInt(args, "slot", 0);
	Int shots = gameMcpArgInt(args, "max_shots", 1);
	if (args.has("button"))
	{
		const std::string name = gameMcpArgString(args, "button");
		const CommandButton *button = TheControlBar ? TheControlBar->findCommandButton(name.c_str()) : nullptr;
		if (!button || button->getCommandType() != GUI_COMMAND_FIRE_WEAPON)
		{
			gameMcpFail("no fire-weapon command button '%s'", name.c_str());
		}
		slot = button->getWeaponSlot();
		shots = button->getMaxShotsToFire();
	}
	if (slot < 0 || slot >= WEAPONSLOT_COUNT || shots == 0 || shots < -1)
	{
		gameMcpFail("invalid weapon slot or shot count");
	}
	const Coord3D position = args.has("x") ? gameMcpArgPosition(args) : *objects[0]->getPosition();
	Object *target = args.has("target") ? gameMcpRequireObject(gameMcpArgInt(args, "target")) : nullptr;
	const GameMessage::Type type = args.has("x") ? GameMessage::MSG_DO_WEAPON_AT_LOCATION :
		(target ? GameMessage::MSG_DO_WEAPON_AT_OBJECT : GameMessage::MSG_DO_WEAPON);
	GameMessage *msg = appendOrder(type, selectObjects(objects), gameMcpArgBool(args, "queue", false));
	msg->appendIntegerArgument(slot);
	if (type == GameMessage::MSG_DO_WEAPON_AT_LOCATION)
	{
		msg->appendLocationArgument(position);
	}
	else if (target)
	{
		msg->appendObjectIDArgument(target->getID());
	}
	msg->appendIntegerArgument(shots);
	if (type == GameMessage::MSG_DO_WEAPON_AT_LOCATION)
	{
		msg->appendObjectIDArgument(target ? target->getID() : INVALID_ID);
	}
	return queued(objects);
}

McpJson cmdAutoFill(const McpJson &args)
{
	std::vector<Object *> objects;
	gameMcpRequireObjects(args, objects);
	appendOrder(GameMessage::MSG_DO_AUTO_FILL, selectObjects(objects), gameMcpArgBool(args, "queue", false));
	return queued(objects);
}

McpJson cmdEnter(const McpJson &args)
{
	std::vector<Object *> objects;
	gameMcpRequireObjects(args, objects);
	Object *target = gameMcpRequireObject(gameMcpArgInt(args, "target"));
	GameMessage *msg = appendOrder(GameMessage::MSG_ENTER, selectObjects(objects), gameMcpArgBool(args, "queue", false));
	msg->appendObjectIDArgument(INVALID_ID);
	msg->appendObjectIDArgument(target->getID());
	return queued(objects);
}

McpJson cmdRally(const McpJson &args)
{
	std::vector<Object *> objects;
	gameMcpRequireObjects(args, objects);
	Player *player = selectObjects(objects);
	Object *target = nullptr;
	if (args.has("target"))
	{
		target = gameMcpRequireObject(gameMcpArgInt(args, "target"));
	}
	Coord3D point;
	point.x = target ? target->getPosition()->x : (Real)gameMcpArgNumber(args, "x");
	point.y = target ? target->getPosition()->y : (Real)gameMcpArgNumber(args, "y");
	point.z = target ? target->getPosition()->z : 0.0f;
	for (size_t i = 0; i < objects.size(); ++i)
	{
		GameMessage *msg = appendOrder(GameMessage::MSG_SET_RALLY_POINT, player);
		msg->appendObjectIDArgument(objects[i]->getID());
		msg->appendLocationArgument(point);
		msg->appendObjectIDArgument(target ? target->getID() : INVALID_ID);
	}
	return queued(objects);
}

McpJson cmdRallyState(const McpJson &args)
{
 Object *obj = gameMcpRequireObject(gameMcpArgInt(args, "id"));
 const ExitInterface *exit = obj->getObjectExitInterface();
 const Coord3D *point = exit ? exit->getRallyPoint() : nullptr;
 AIUpdateInterface *ai = obj->getAIUpdateInterface();
 McpJson result = McpJson::makeObject().set("id", (Int)obj->getID()).set("has_exit", exit != nullptr)
  .set("rally", point != nullptr).set("target", (Int)obj->getRallyTargetID())
  .set("air", obj->canGuardAir()).set("contained", obj->getContainedBy() ? (Int)obj->getContainedBy()->getID() : 0);
 Coord3D display;
 Object *displayTarget = nullptr;
 const Bool shown = TheControlBar && TheControlBar->getDisplayedRallyPoint(obj, display, displayTarget);
 result.set("displayed", shown).set("display_target", displayTarget ? (Int)displayTarget->getID() : 0);
 if (shown)
 {
  result.set("display_x", display.x).set("display_y", display.y);
  std::vector<Coord3D> path;
  RallyPreviewPath::build(obj, display, displayTarget, path);
  McpJson points = McpJson::makeArray();
  for (size_t i = 0; i < path.size(); ++i)
  {
   points.push(McpJson::makeObject().set("x", path[i].x).set("y", path[i].y));
  }
  result.set("visual_path", points);
  result.set("direction_arrows", McpJson::makeArray());
  if (displayTarget && !path.empty())
  {
   McpJson corners = McpJson::makeArray();
   for (Int corner = 0; corner < 4; ++corner)
   {
    RallyPreviewPath::brackets(displayTarget, corner, path);
    McpJson points = McpJson::makeArray();
    for (size_t i = 0; i < path.size(); ++i)
    {
     points.push(McpJson::makeObject().set("x", path[i].x).set("y", path[i].y));
    }
    corners.push(points);
   }
   // The collision guide is retained for path diagnostics. Building highlights use the shared selection decal.
   result.set("target_brackets", corners).set("target_brackets_basis", "collision");
   result.set("target_decal_active", displayTarget->getDrawable() && displayTarget->getDrawable()->isRallyTargetHighlighted());
  }
 }
 if (args.has("candidate"))
 {
  result.set("eligible", Object::isRallyDestination(obj, gameMcpRequireObject(gameMcpArgInt(args, "candidate"))));
 }
 Coord3D spawn = *obj->getPosition();
 if (exit && exit->getExitPosition(spawn))
 {
  result.set("spawn_x", spawn.x).set("spawn_y", spawn.y).set("spawn_z", spawn.z);
 }
 const Coord3D anchor = RallyPreviewPath::entrance(obj);
 result.set("anchor_x", anchor.x).set("anchor_y", anchor.y);
 const RallyPreviewPath::Corridor corridor(obj);
 result.set("door_x", corridor.door.x).set("door_y", corridor.door.y)
  .set("approach_x", corridor.approach.x).set("approach_y", corridor.approach.y).set("ground_exit", corridor.ground);
 const char *bones[] = {"ExitStart", "ExitStart01", "ExitEnd", "ExitEnd01"};
 McpJson exits = McpJson::makeArray();
 for (Int i = 0; i < 4; ++i)
 {
  Coord3D bone;
  if (obj->getSingleLogicalBonePosition(bones[i], &bone, nullptr))
  {
   exits.push(McpJson::makeObject().set("name", bones[i]).set("x", bone.x).set("y", bone.y));
  }
 }
 result.set("exit_bones", exits);
 Coord3D entrance;
 if (exit && exit->getNaturalRallyPoint(entrance, FALSE))
 {
  result.set("entrance_x", entrance.x).set("entrance_y", entrance.y);
 }
 if (point) result.set("x", point->x).set("y", point->y);
 if (ai) result.set("phase", ai->getRallyRoutingPhase()).set("destination", (Int)ai->getRallyRoutingTarget());
 if ((obj->getContain() && obj->getContain()->isTunnelContain())) result.set("auto_exit", obj->getControllingPlayer()->getTunnelSystem()->isAutoExitTunnel(obj));
 return result;
}

McpJson cmdRallyNetwork(const McpJson &args)
{
 std::vector<Object *> objects;
 gameMcpRequireObjects(args, objects);
 std::vector<RallyPreviewPath::Route> routes;
 for (size_t i = 0; i < objects.size(); ++i)
 {
  Coord3D destination;
  Object *target = nullptr;
  if (TheControlBar && TheControlBar->getDisplayedRallyPoint(objects[i], destination, target))
  {
   RallyPreviewPath::Route route(objects[i], target);
   RallyPreviewPath::build(objects[i], destination, target, route.points);
   if (route.points.size() > 1)
   {
    routes.push_back(route);
   }
  }
 }
 const RallyPreviewPath::Network &network = RallyPreviewPath::network(routes);
 McpJson result = McpJson::makeObject();
 for (Int kind = 0; kind < 3; ++kind)
 {
  const std::vector<RallyPreviewPath::Route> &list = kind == 0 ? routes : (kind == 1 ? network.routes : network.strokes);
  McpJson output = McpJson::makeArray();
  for (size_t i = 0; i < list.size(); ++i)
  {
   McpJson points = McpJson::makeArray();
   for (size_t j = 0; j < list[i].points.size(); ++j)
   {
    points.push(McpJson::makeObject().set("x", list[i].points[j].x).set("y", list[i].points[j].y).set("z", list[i].points[j].z));
   }
   output.push(McpJson::makeObject().set("source", (Int)list[i].source->getID())
    .set("target", list[i].target ? (Int)list[i].target->getID() : 0).set("points", points)
    .set("length", RallyPreviewPath::length(list[i].points)));
  }
  result.set(kind == 0 ? "raw" : (kind == 1 ? "routes" : "strokes"), output);
 }
 return result;
}

McpJson cmdTunnelMode(const McpJson &args)
{
	std::vector<Object *> objects;
	gameMcpRequireObjects(args, objects);
	appendOrder(GameMessage::MSG_TOGGLE_TUNNEL_AUTO_POP, selectObjects(objects));
	return queued(objects);
}

McpJson cmdEvacuate(const McpJson &args)
{
	std::vector<Object *> objects;
	gameMcpRequireObjects(args, objects);
	appendOrder(gameMcpArgBool(args, "to_work", false) ? GameMessage::MSG_EVACUATE_TO_WORK : GameMessage::MSG_EVACUATE, selectObjects(objects), gameMcpArgBool(args, "queue", false));
	return queued(objects);
}

McpJson cmdPurchaseScience(const McpJson &args)
{
	Player *player = gameMcpPlayerArg(args, "player");
	const std::string name = gameMcpArgString(args, "science");
	const ScienceType science = TheScienceStore->getScienceFromInternalName(name.c_str());
	if (science == SCIENCE_INVALID) {
		gameMcpFail("unknown science '%s'", name.c_str());
	}
	GameMessage *msg = appendOrder(GameMessage::MSG_PURCHASE_SCIENCE, player);
	msg->appendIntegerArgument(science);
	return McpJson::makeObject().set("queued", true).set("player", gameMcpPlayerName(player)).set("frame", TheGameLogic->getFrame());
}

} // namespace

void gameMcpRegisterOrderCommands()
{
	gameMcpRegisterCommand("orders.rally_network", cmdRallyNetwork, "{ids} Reports stable client routes and shared rendered strokes.");
	gameMcpRegisterCommand("orders.rally_state", cmdRallyState, "{id} Reports the live rally destination and routing phase.");
	gameMcpRegisterCommand("orders.rally", cmdRally, "{ids, target | x,y} Sets rally destinations using the normal order message.");
	gameMcpRegisterCommand("orders.tunnel_mode", cmdTunnelMode, "{ids} Toggles native tunnel auto exit.");
	gameMcpRegisterCommand("orders.move", cmdMove, "{ids, x, y, attack_move?, smart?, reverse?, target?} Moves units; attack_move target selects a specific enemy and smart sets the ground-target preference.");
	gameMcpRegisterCommand("orders.attack", cmdAttack, "{ids, target, force?} | {ids, x, y} Attacks an object, or fires at the ground.");
	gameMcpRegisterCommand("orders.hold_fire", cmdHoldFire, "{ids} Toggles Hold Fire through the normal player order.");
	gameMcpRegisterCommand("orders.dock", cmdDock, "{ids, target, queue?} Sends the normal resource docking order.");
	gameMcpRegisterCommand("orders.stop", cmdStop, "{ids} Stops units.");
	gameMcpRegisterCommand("orders.auto_fill", cmdAutoFill, "{ids, queue?} Orders selected transports to collect nearby infantry.");
	gameMcpRegisterCommand("orders.enter", cmdEnter, "{ids, target, queue?} Orders units to enter a container.");
	gameMcpRegisterCommand("orders.evacuate", cmdEvacuate, "{ids, queue?, to_work?} Orders containers to evacuate through the normal command path.");
	gameMcpRegisterCommand("orders.guard", cmdGuard, "{ids, target | x, y, mode=0} Guards an object or position (mode 0 normal, 1 without pursuit, 2 flying units only).");
	gameMcpRegisterCommand("orders.sell", cmdSell, "{ids} Sells structures.");
	gameMcpRegisterCommand("orders.build", cmdBuild, "{dozer, template, x, y, angle=0, queue?} A dozer or worker builds a structure, optionally after its current action.");
	gameMcpRegisterCommand("orders.produce", cmdProduce, "{factory, template, count=1} Queues units in a production building.");
	gameMcpRegisterCommand("orders.upgrade", cmdUpgrade, "{id, upgrade} Queues an upgrade in an object.");
	gameMcpRegisterCommand("orders.special_power", cmdSpecialPower,
		"{id, power | button, target | x, y, angle?, options?, queue?, selection_source?} Uses or queues a special power. selection_source uses the selected group as the UI does.");
	gameMcpRegisterCommand("orders.weapon", cmdWeapon,
		"{ids, button | slot=0, max_shots=1, target? | x?, y?, queue?} Uses or queues a weapon ability with the same arguments as a command button.");
	gameMcpRegisterCommand("orders.purchase_science", cmdPurchaseScience, "{player?, science} Buys a general's power with science points.");
}

#endif // RTS_GAME_MCP
