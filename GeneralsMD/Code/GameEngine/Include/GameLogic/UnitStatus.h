#pragma once
#include "Common/AsciiString.h"
#include "Common/GameType.h"
#include "GameLogic/UnitActivity.h"
#include <vector>
class Object;
class SpecialPowerTemplate;

struct UnitStatusInfo
{
	AsciiString key;
	AsciiString name;
	AsciiString icon;
	AsciiString detail;
	UnsignedInt level;
	Int disposition;
	UnsignedInt remainingFrames;
	UnsignedInt durationFrames;
	UnsignedInt stacks;
	ObjectID source;
	UnitStatusInfo() : level(0), disposition(0), remainingFrames(0), durationFrames(0), stacks(1), source(INVALID_ID) {}
};

struct UnitRangeInfo
{
	AsciiString name;
	Real radius;
	Int kind;
	UnitRangeInfo(const char *n, Real r, Int k) : name(n), radius(r), kind(k) {}
};

class ThingTemplate;
class Player;
void collectTemplateRanges(const ThingTemplate *, std::vector<UnitRangeInfo> &, const Object *object = nullptr, const Player *player = nullptr);
Real getUnitAttackRadius(const Object *object, Int depth = 0);
void collectUnitRanges(Object *object, std::vector<UnitRangeInfo> &ranges);
void collectAbilityRanges(Object *object, const SpecialPowerTemplate *power, std::vector<UnitRangeInfo> &ranges);
void collectStatusCatalog(std::vector<UnitStatusInfo> &effects);
void collectUnitStatuses(Object *object, std::vector<UnitStatusInfo> &effects);
Bool getUnitActivity(Object *object, UnitActivityInfo &activity);
