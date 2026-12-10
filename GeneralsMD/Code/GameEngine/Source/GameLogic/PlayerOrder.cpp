#include "PreRTS.h"
#include "GameLogic/PlayerOrder.h"
#include "GameClient/OrderFeedback.h"
#include "GameClient/ControlBar.h"
#include "Common/ActionManager.h"
#include "Common/Xfer.h"
#include "GameLogic/GameLogic.h"
#include "GameLogic/Object.h"
#include "GameLogic/PartitionManager.h"
#include "Common/Player.h"
#include "Common/SpecialPower.h"
#include "GameLogic/Module/AIUpdate.h"
#include "GameLogic/Module/ContainModule.h"
#include "GameLogic/Module/DozerAIUpdate.h"
#include "GameLogic/Module/SpecialPowerUpdateModule.h"
#include "GameLogic/Module/SpecialPowerModule.h"

PlayerOrder::PlayerOrder() : type(GameMessage::MSG_INVALID), player(-1), feedbackFrame(OrderFeedback::NO_FRAME),
	attackCohortID(0), attackCohortFrame(0) {}

Bool PlayerOrder::supports(GameMessage::Type t)
{
	switch (t)
	{
		case GameMessage::MSG_DO_MOVETO:
		case GameMessage::MSG_DO_REVERSE_MOVETO:
		case GameMessage::MSG_DO_FORCEMOVETO:
		case GameMessage::MSG_DO_ATTACKMOVETO:
		case GameMessage::MSG_DO_ATTACK_OBJECT:
		case GameMessage::MSG_DO_FORCE_ATTACK_OBJECT:
		case GameMessage::MSG_DO_FORCE_ATTACK_GROUND:
		case GameMessage::MSG_DO_GUARD_POSITION:
		case GameMessage::MSG_DO_GUARD_OBJECT:
		case GameMessage::MSG_ENTER:
		case GameMessage::MSG_GET_REPAIRED:
		case GameMessage::MSG_GET_HEALED:
		case GameMessage::MSG_DO_REPAIR:
		case GameMessage::MSG_RESUME_CONSTRUCTION:
		case GameMessage::MSG_DO_SPECIAL_POWER:
		case GameMessage::MSG_DO_SPECIAL_POWER_AT_LOCATION:
		case GameMessage::MSG_DO_SPECIAL_POWER_AT_OBJECT:
		case GameMessage::MSG_DO_SPECIAL_POWER_AT_MULTIPLE_LOCATIONS:
		case GameMessage::MSG_DO_WEAPON:
		case GameMessage::MSG_DO_WEAPON_AT_LOCATION:
		case GameMessage::MSG_DO_WEAPON_AT_OBJECT:
		case GameMessage::MSG_DOZER_CONSTRUCT:
		case GameMessage::MSG_DOZER_CONSTRUCT_LINE:
		case GameMessage::MSG_SWITCH_WEAPONS:
		case GameMessage::MSG_TOGGLE_DEPLOY:
		case GameMessage::MSG_TOGGLE_FIRE_WEAPON:
		case GameMessage::MSG_INTERNET_HACK:
		case GameMessage::MSG_EVACUATE:
		case GameMessage::MSG_EVACUATE_TO_WORK:
		case GameMessage::MSG_COMBATDROP_AT_OBJECT:
		case GameMessage::MSG_COMBATDROP_AT_LOCATION:
		case GameMessage::MSG_DO_AUTO_FILL:
			return TRUE;
		default:
			return FALSE;
	}
}

Bool PlayerOrder::read(const GameMessage *msg, Bool wrapped)
{
	attackCohortID = 0;
	attackCohortFrame = 0;
	arguments.clear();
	const Int offset = wrapped ? 1 : 0;
	if (!msg || msg->getArgumentCount() < offset || msg->getArgumentCount() > 64)
	{
		return FALSE;
	}
	if (wrapped && msg->getArgumentDataType(0) != ARGUMENTDATATYPE_INTEGER)
	{
		return FALSE;
	}
	type = wrapped ? (GameMessage::Type)msg->getArgument(0)->integer : msg->getType();
	player = msg->getPlayerIndex();
	if (!supports(type))
	{
		return FALSE;
	}
	for (Int i = offset; i < msg->getArgumentCount(); ++i)
	{
		PlayerOrderArgument arg;
		arg.type = msg->getArgumentDataType(i);
		if (arg.type != ARGUMENTDATATYPE_INTEGER && arg.type != ARGUMENTDATATYPE_REAL &&
			arg.type != ARGUMENTDATATYPE_BOOLEAN && arg.type != ARGUMENTDATATYPE_OBJECTID &&
			arg.type != ARGUMENTDATATYPE_LOCATION)
		{
			return FALSE;
		}
		arg.value = *msg->getArgument(i);
		arguments.push_back(arg);
	}
	const size_t count = arguments.size();
	const GameMessageArgumentDataType I = ARGUMENTDATATYPE_INTEGER;
	const GameMessageArgumentDataType O = ARGUMENTDATATYPE_OBJECTID;
	const GameMessageArgumentDataType L = ARGUMENTDATATYPE_LOCATION;
	const GameMessageArgumentDataType B = ARGUMENTDATATYPE_BOOLEAN;
	const GameMessageArgumentDataType R = ARGUMENTDATATYPE_REAL;
	std::vector<GameMessageArgumentDataType> schema;
	if (isConstruction())
	{
		schema.push_back(I); schema.push_back(L); schema.push_back(R);
		if (type == GameMessage::MSG_DOZER_CONSTRUCT_LINE)
		{
			schema.push_back(L);
		}
	}
	else if (type == GameMessage::MSG_TOGGLE_DEPLOY || type == GameMessage::MSG_INTERNET_HACK ||
		type == GameMessage::MSG_EVACUATE_TO_WORK || type == GameMessage::MSG_DO_AUTO_FILL)
	{
	}
	else if (type == GameMessage::MSG_EVACUATE)
	{
		if (count == 1)
		{
			schema.push_back(L);
		}
	}
	else if (type == GameMessage::MSG_SWITCH_WEAPONS)
	{
		schema.push_back(I);
	}
	else if (isMove() || type == GameMessage::MSG_DO_FORCE_ATTACK_GROUND || type == GameMessage::MSG_COMBATDROP_AT_LOCATION)
	{
		schema.push_back(L);
	}
	else if (type == GameMessage::MSG_DO_ATTACKMOVETO)
	{
		schema.push_back(L);
		if (count >= 2)
		{
			schema.push_back(B);
		}
		if (count == 3)
		{
			schema.push_back(O);
		}
	}
	else if (type == GameMessage::MSG_DO_SPECIAL_POWER)
	{
		schema.push_back(I); schema.push_back(I); schema.push_back(O);
	}
	else if (type == GameMessage::MSG_DO_SPECIAL_POWER_AT_LOCATION)
	{
		schema.push_back(I); schema.push_back(L);
		if (count == 6)
		{
			schema.push_back(R);
		}
		schema.push_back(O); schema.push_back(I); schema.push_back(O);
	}
	else if (type == GameMessage::MSG_DO_SPECIAL_POWER_AT_OBJECT)
	{
		schema.push_back(I); schema.push_back(O); schema.push_back(I); schema.push_back(O);
	}
	else if (type == GameMessage::MSG_DO_SPECIAL_POWER_AT_MULTIPLE_LOCATIONS)
	{
		if (count < 5 || arguments[1].type != I || arguments[1].value.integer < 1 || arguments[1].value.integer > 59)
		{
			return FALSE;
		}
		schema.push_back(I); schema.push_back(I);
		for (Int i = 0; i < arguments[1].value.integer; ++i)
		{
			schema.push_back(L);
		}
		schema.push_back(I); schema.push_back(O);
	}
	else if (type == GameMessage::MSG_DO_WEAPON || type == GameMessage::MSG_TOGGLE_FIRE_WEAPON)
	{
		schema.push_back(I); schema.push_back(I);
	}
	else if (type == GameMessage::MSG_DO_WEAPON_AT_LOCATION || type == GameMessage::MSG_DO_WEAPON_AT_OBJECT)
	{
		schema.push_back(I); schema.push_back(type == GameMessage::MSG_DO_WEAPON_AT_OBJECT ? O : L); schema.push_back(I);
		if (type == GameMessage::MSG_DO_WEAPON_AT_LOCATION && count == 4)
		{
			schema.push_back(O);
		}
	}
	else if (type == GameMessage::MSG_DO_GUARD_OBJECT || type == GameMessage::MSG_DO_GUARD_POSITION)
	{
		schema.push_back(type == GameMessage::MSG_DO_GUARD_OBJECT ? O : L); schema.push_back(I);
	}
	else if (type == GameMessage::MSG_ENTER)
	{
		schema.push_back(O); schema.push_back(O);
	}
	else
	{
		schema.push_back(O);
	}
	if (schema.size() != count)
	{
		return FALSE;
	}
	for (size_t i = 0; i < count; ++i)
	{
		if (schema[i] != arguments[i].type)
		{
			return FALSE;
		}
	}
	return TRUE;
}

GameMessage *PlayerOrder::createMessage(Bool wrapped) const
{
	GameMessage *msg = newInstance(GameMessage)(wrapped ? GameMessage::MSG_QUEUE_PLAYER_ORDER : type);
	msg->friend_setPlayerIndex(player);
	if (wrapped)
	{
		msg->appendIntegerArgument((Int)type);
	}
	for (size_t i = 0; i < arguments.size(); ++i)
	{
		const PlayerOrderArgument &arg = arguments[i];
		switch (arg.type)
		{
			case ARGUMENTDATATYPE_INTEGER: msg->appendIntegerArgument(arg.value.integer); break;
			case ARGUMENTDATATYPE_REAL: msg->appendRealArgument(arg.value.real); break;
			case ARGUMENTDATATYPE_BOOLEAN: msg->appendBooleanArgument(arg.value.boolean); break;
			case ARGUMENTDATATYPE_OBJECTID: msg->appendObjectIDArgument(arg.value.objectID); break;
			case ARGUMENTDATATYPE_LOCATION: msg->appendLocationArgument(arg.value.location); break;
		}
	}
	return msg;
}

ObjectID PlayerOrder::explicitSource() const
{
	if (type == GameMessage::MSG_DO_SPECIAL_POWER || type == GameMessage::MSG_DO_SPECIAL_POWER_AT_LOCATION ||
		type == GameMessage::MSG_DO_SPECIAL_POWER_AT_OBJECT || type == GameMessage::MSG_DO_SPECIAL_POWER_AT_MULTIPLE_LOCATIONS)
	{
		for (size_t i = arguments.size(); i > 0; --i)
		{
			if (arguments[i - 1].type == ARGUMENTDATATYPE_OBJECTID)
			{
				return arguments[i - 1].value.objectID;
			}
		}
	}
	return INVALID_ID;
}

ObjectID PlayerOrder::target() const
{
	if (type == GameMessage::MSG_DO_WEAPON_AT_LOCATION || type == GameMessage::MSG_DO_SPECIAL_POWER_AT_LOCATION)
	{
		return INVALID_ID;
	}
	if (type == GameMessage::MSG_ENTER && arguments.size() == 2)
	{
		return arguments[1].value.objectID;
	}
	const ObjectID source = explicitSource();
	for (size_t i = 0; i < arguments.size(); ++i)
	{
		if (arguments[i].type == ARGUMENTDATATYPE_OBJECTID && arguments[i].value.objectID != source)
		{
			return arguments[i].value.objectID;
		}
	}
	return INVALID_ID;
}

Bool PlayerOrder::destination(Coord3D &pos) const
{
	for (size_t i = 0; i < arguments.size(); ++i)
	{
		if (arguments[i].type == ARGUMENTDATATYPE_LOCATION)
		{
			pos = arguments[i].value.location;
			return TRUE;
		}
	}
	Object *object = TheGameLogic->findObjectByID(target());
	if (object && !object->isEffectivelyDead())
	{
		pos = *object->getPosition();
		return TRUE;
	}
	return FALSE;
}

Bool PlayerOrder::isMove() const
{
	return type == GameMessage::MSG_DO_MOVETO || type == GameMessage::MSG_DO_REVERSE_MOVETO ||
		type == GameMessage::MSG_DO_FORCEMOVETO;
}

Bool PlayerOrder::isAttack() const
{
	return type == GameMessage::MSG_DO_ATTACKMOVETO || type == GameMessage::MSG_DO_ATTACK_OBJECT ||
		type == GameMessage::MSG_DO_FORCE_ATTACK_OBJECT || type == GameMessage::MSG_DO_FORCE_ATTACK_GROUND;
}

Bool PlayerOrder::isAbility() const
{
	return type == GameMessage::MSG_DO_SPECIAL_POWER || type == GameMessage::MSG_DO_SPECIAL_POWER_AT_LOCATION ||
		type == GameMessage::MSG_DO_SPECIAL_POWER_AT_MULTIPLE_LOCATIONS ||
		type == GameMessage::MSG_DO_SPECIAL_POWER_AT_OBJECT || type == GameMessage::MSG_DO_WEAPON ||
		type == GameMessage::MSG_DO_WEAPON_AT_OBJECT || type == GameMessage::MSG_DO_WEAPON_AT_LOCATION ||
		type == GameMessage::MSG_SWITCH_WEAPONS || type == GameMessage::MSG_TOGGLE_DEPLOY ||
		type == GameMessage::MSG_TOGGLE_FIRE_WEAPON || type == GameMessage::MSG_INTERNET_HACK ||
		type == GameMessage::MSG_EVACUATE || type == GameMessage::MSG_EVACUATE_TO_WORK ||
		type == GameMessage::MSG_COMBATDROP_AT_OBJECT || type == GameMessage::MSG_COMBATDROP_AT_LOCATION ||
		type == GameMessage::MSG_DO_AUTO_FILL;
}

Bool PlayerOrder::isConstruction() const
{
	return type == GameMessage::MSG_DOZER_CONSTRUCT || type == GameMessage::MSG_DOZER_CONSTRUCT_LINE;
}

const char *PlayerOrder::label() const
{
	if (isConstruction())
	{
		return "Build";
	}
	if (isMove())
	{
		return "Move";
	}
	if (isAttack())
	{
		return "Attack";
	}
	if (isAbility())
	{
		return "Ability";
	}
	if (type == GameMessage::MSG_ENTER)
	{
		return "Enter";
	}
	if (type == GameMessage::MSG_DO_GUARD_POSITION || type == GameMessage::MSG_DO_GUARD_OBJECT)
	{
		return "Guard";
	}
	return "Interact";
}

void PlayerOrder::xfer(Xfer *xfer, Bool includeAttackCohort)
{
	if (includeAttackCohort)
	{
		xfer->xferUnsignedInt(&attackCohortID);
		xfer->xferUnsignedInt(&attackCohortFrame);
	}
	else
	{
		attackCohortID = 0;
		attackCohortFrame = 0;
	}
	xfer->xferUser(&type, sizeof(type));
	xfer->xferInt(&player);
	UnsignedInt count = (UnsignedInt)arguments.size();
	xfer->xferUnsignedInt(&count);
	if (count > 64)
	{
		throw XFER_READ_ERROR;
	}
	if (xfer->getXferMode() == XFER_LOAD)
	{
		feedbackFrame = OrderFeedback::NO_FRAME;
		arguments.resize(count);
	}
	for (UnsignedInt i = 0; i < count; ++i)
	{
		PlayerOrderArgument &arg = arguments[i];
		xfer->xferUser(&arg.type, sizeof(arg.type));
		switch (arg.type)
		{
			case ARGUMENTDATATYPE_INTEGER: xfer->xferInt(&arg.value.integer); break;
			case ARGUMENTDATATYPE_REAL: xfer->xferReal(&arg.value.real); break;
			case ARGUMENTDATATYPE_BOOLEAN: xfer->xferBool(&arg.value.boolean); break;
			case ARGUMENTDATATYPE_OBJECTID: xfer->xferObjectID(&arg.value.objectID); break;
			case ARGUMENTDATATYPE_LOCATION: xfer->xferCoord3D(&arg.value.location); break;
			default: throw XFER_READ_ERROR;
		}
	}
	if (xfer->getXferMode() == XFER_LOAD)
	{
		GameMessage *msg = createMessage();
		PlayerOrder validated;
		const Bool valid = validated.read(msg);
		deleteInstance(msg);
		if (!valid)
		{
			throw XFER_READ_ERROR;
		}
	}
}

Bool AIUpdateInterface::enqueuePlayerOrder(const PlayerOrder &order)
{
	Object *obj = getObject();
	if (obj->isEffectivelyDead() || !obj->getControllingPlayer() ||
		obj->getControllingPlayer()->getPlayerIndex() != order.player || m_playerOrders.size() >= 64)
	{
		return FALSE;
	}
	if (getProductionFollowID() != INVALID_ID)
	{
		clearProductionFollow();
		if (getAIStateType() != AI_FOLLOW_EXITPRODUCTION_PATH)
		{
			aiIdle(CMD_FROM_AI);
		}
	}
	m_playerOrders.push_back(order);
	m_playerOrders.back().feedbackFrame = TheGameLogic->getFrame();
	setWakeFrame(obj, UPDATE_SLEEP_NONE);
	return TRUE;
}

void AIUpdateInterface::notePlayerOrder(const PlayerOrder &order)
{
	clearProductionFollow();
	m_activePlayerOrder = order;
	m_hasPlayerOrder = TRUE;
	m_playerOrderFrame = TheGameLogic->getFrame();
	setWakeFrame(getObject(), UPDATE_SLEEP_NONE);
}

void AIUpdateInterface::clearPlayerOrders()
{
	m_playerOrders.clear();
	m_hasPlayerOrder = FALSE;
	m_playerOrderFrame = 0;
}

static Object *findDeferredPowerTarget(Object *source, const SpecialPowerTemplate *power,
	UnsignedInt options, const Coord3D &position)
{
	Object *best = nullptr;
	Real bestDistance = 0;
	PartitionFilterStealthedAndUndetected detected(source, FALSE);
	for (Object *target = TheGameLogic->getFirstObject(); target; target = target->getNextObject())
	{
		if (target->isEffectivelyDead() || target->getContainedBy() ||
			target->getShroudedStatus(source->getControllingPlayer()->getPlayerIndex()) != OBJECTSHROUD_CLEAR ||
			!static_cast<PartitionFilter &>(detected).allow(target))
		{
			continue;
		}
		const Relationship relation = source->getRelationship(target);
		const UnsignedInt required = relation == ENEMIES ? NEED_TARGET_ENEMY_OBJECT :
			(relation == ALLIES ? NEED_TARGET_ALLY_OBJECT : NEED_TARGET_NEUTRAL_OBJECT);
		const Real dx = target->getPosition()->x - position.x;
		const Real dy = target->getPosition()->y - position.y;
		const Real distance = dx * dx + dy * dy;
		const Real radius = 100.0f + __min(100.0f, target->getGeometryInfo().getBoundingCircleRadius());
		if (!(options & required) || distance > radius * radius ||
			!TheActionManager->canDoSpecialPowerAtObject(source, target, CMD_FROM_PLAYER, power, options))
		{
			continue;
		}
		if (!best || distance < bestDistance || (distance == bestDistance && target->getID() < best->getID()))
		{
			best = target;
			bestDistance = distance;
		}
	}
	return best;
}

Bool AIUpdateInterface::hasMovementContinuation() const
{
	if (getObject()->getContainedBy() || getObject()->isDisabled())
	{
		return FALSE;
	}
	if (m_rallyPhase == 1 || m_rallyPhase == 5)
	{
		const Object *target = TheGameLogic->findObjectByID(m_rallyDestinationID);
		return target && !target->isEffectivelyDead() && !target->testStatus(OBJECT_STATUS_UNDER_CONSTRUCTION);
	}
	if (m_hasPlayerOrder && m_activePlayerOrder.isMove() && !m_playerOrders.empty())
	{
		Coord3D next;
		return m_playerOrders.front().destination(next);
	}
	return FALSE;
}

void AIUpdateInterface::updatePlayerOrders()
{
	if (!m_hasPlayerOrder && m_playerOrders.empty())
	{
		return;
	}
	Object *obj = getObject();
	const PlayerOrder &first = m_hasPlayerOrder ? m_activePlayerOrder : m_playerOrders.front();
	if (obj->isEffectivelyDead() || !obj->getControllingPlayer() ||
		obj->getControllingPlayer()->getPlayerIndex() != first.player)
	{
		clearPlayerOrders();
		return;
	}
	if (obj->getContainedBy() || obj->isDisabled() || m_queueForPathFrame != 0)
	{
		return;
	}
	DozerAIInterface *dozer = getDozerAIInterface();
	if (dozer && m_hasPlayerOrder && (m_activePlayerOrder.isConstruction() ||
		m_activePlayerOrder.type == GameMessage::MSG_RESUME_CONSTRUCTION || m_activePlayerOrder.type == GameMessage::MSG_DO_REPAIR) &&
		dozer->isAnyTaskPending())
	{
		return;
	}
	const ContainModuleInterface *contain = obj->getContain();
	if (contain && contain->hasObjectsWantingToEnterOrExit())
	{
		return;
	}
	Bool abilityActive = FALSE;
	for (BehaviorModule **module = obj->getBehaviorModules(); module && *module; ++module)
	{
		const SpecialPowerUpdateInterface *power = (*module)->getSpecialPowerUpdateInterface();
		if (power && power->isActive())
		{
			abilityActive = TRUE;
		}
	}
	if (m_hasPlayerOrder)
	{
		if (TheGameLogic->getFrame() - m_playerOrderFrame < 2 || abilityActive || isBusy())
		{
			return;
		}
		const PlayerOrder &active = m_activePlayerOrder;
		const ObjectID targetID = active.target();
		const Object *target = TheGameLogic->findObjectByID(targetID);
		const Bool targetGone = targetID != INVALID_ID && (!target || target->isEffectivelyDead());
		if (!targetGone)
		{
			if (active.type == GameMessage::MSG_DO_GUARD_POSITION || active.type == GameMessage::MSG_DO_GUARD_OBJECT ||
				active.type == GameMessage::MSG_DO_FORCE_ATTACK_GROUND)
			{
				return;
			}
			if (isMoving() || !isIdle())
			{
				return;
			}
		}
		m_hasPlayerOrder = FALSE;
	}
	else if (isMoving() || isBusy() || abilityActive)
	{
		return;
	}
	while (!m_playerOrders.empty())
	{
		PlayerOrder next = m_playerOrders.front();
		const ObjectID targetID = next.target();
		const Object *target = TheGameLogic->findObjectByID(targetID);
		if (targetID != INVALID_ID && (!target || target->isEffectivelyDead()))
		{
			m_playerOrders.erase(m_playerOrders.begin());
			continue;
		}
		if (next.type == GameMessage::MSG_DO_SPECIAL_POWER || next.type == GameMessage::MSG_DO_SPECIAL_POWER_AT_LOCATION ||
			next.type == GameMessage::MSG_DO_SPECIAL_POWER_AT_OBJECT || next.type == GameMessage::MSG_DO_SPECIAL_POWER_AT_MULTIPLE_LOCATIONS)
		{
			const SpecialPowerTemplate *power = TheSpecialPowerStore->findSpecialPowerTemplateByID(next.arguments[0].value.integer);
			const SpecialPowerModuleInterface *module = power ? obj->getSpecialPowerModule(power) : nullptr;
			if (!module)
			{
				m_playerOrders.erase(m_playerOrders.begin());
				continue;
			}
			if (module && module->getReadyFrame() != FOREVER && module->getReadyFrame() > TheGameLogic->getFrame())
			{
				return;
			}
			if (next.type == GameMessage::MSG_DO_SPECIAL_POWER_AT_LOCATION)
			{
				const Coord3D point = next.arguments[1].value.location;
				const UnsignedInt options = next.arguments[next.arguments.size() - 2].value.integer;
				const Bool objectPower = (options & COMMAND_OPTION_NEED_OBJECT_TARGET) != 0;
				Object *resolved = objectPower ? findDeferredPowerTarget(obj, power, options, point) : nullptr;
				const Bool valid = objectPower ? resolved != nullptr :
					TheActionManager->canDoSpecialPowerAtLocation(obj, &point, CMD_FROM_PLAYER, power, nullptr, options);
				if (!valid)
				{
					Coord3D previous;
					const Bool approached = m_activePlayerOrder.isMove() && m_activePlayerOrder.destination(previous) &&
						fabsf(previous.x - point.x) < 1.0f && fabsf(previous.y - point.y) < 1.0f;
					if (!approached && !obj->isKindOf(KINDOF_IMMOBILE) &&
						ThePartitionManager->getShroudStatusForPlayer(next.player, &point) != CELLSHROUD_CLEAR)
					{
						// Reveal the requested area before resolving an object; retain the queued ability.
						PlayerOrder approach = next;
						approach.type = GameMessage::MSG_DO_MOVETO;
						approach.arguments.assign(1, next.arguments[1]);
						notePlayerOrder(approach);
						aiMoveToPosition(&point, CMD_FROM_AI);
						return;
					}
					m_playerOrders.erase(m_playerOrders.begin());
					continue;
				}
				if (objectPower)
				{
					const ObjectID sourceID = next.explicitSource();
					next.type = GameMessage::MSG_DO_SPECIAL_POWER_AT_OBJECT;
					next.arguments.resize(4);
					next.arguments[1].type = ARGUMENTDATATYPE_OBJECTID;
					next.arguments[1].value.objectID = resolved->getID();
					next.arguments[2].type = ARGUMENTDATATYPE_INTEGER;
					next.arguments[2].value.integer = options;
					next.arguments[3].type = ARGUMENTDATATYPE_OBJECTID;
					next.arguments[3].value.objectID = sourceID;
				}
			}
		}
		m_playerOrders.erase(m_playerOrders.begin());
		notePlayerOrder(next);
		GameMessage *msg = next.createMessage();
		TheGameLogic->logicMessageDispatcher(msg, obj);
		deleteInstance(msg);
		break;
	}
}
