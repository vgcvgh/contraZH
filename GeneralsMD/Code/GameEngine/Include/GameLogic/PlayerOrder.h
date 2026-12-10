#pragma once

#include "Common/MessageStream.h"
#include <vector>

class Xfer;
class Object;

struct PlayerOrderArgument
{
	GameMessageArgumentDataType type;
	GameMessageArgumentType value;
};

class PlayerOrder
{
public:
	PlayerOrder();
	static Bool supports(GameMessage::Type type);
	Bool read(const GameMessage *message, Bool wrapped = FALSE);
	GameMessage *createMessage(Bool wrapped = FALSE) const;
	ObjectID explicitSource() const;
	ObjectID target() const;
	Bool destination(Coord3D &position) const;
	const char *label() const;
	Bool isAttack() const;
	Bool isMove() const;
	Bool isAbility() const;
	Bool isConstruction() const;
	void xfer(Xfer *xfer, Bool includeAttackCohort = TRUE);
	GameMessage::Type type;
	Int player;
	UnsignedInt feedbackFrame;
	UnsignedInt attackCohortID;
	UnsignedInt attackCohortFrame;
	std::vector<PlayerOrderArgument> arguments;
};
