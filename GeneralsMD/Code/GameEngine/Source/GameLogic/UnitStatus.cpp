#include "PreRTS.h"
#include "Common/ThingTemplate.h"
#include "Common/Player.h"
#include "GameLogic/Module/WeaponSetUpgrade.h"
#include "GameLogic/UnitStatus.h"
#include "Common/NameKeyGenerator.h"
#include "GameLogic/Object.h"
#include "GameLogic/GameLogic.h"
#include "GameLogic/Module/BuffEffectHelper.h"
#include "GameLogic/Module/TempWeaponBonusHelper.h"
#include "GameLogic/Module/StatusDamageHelper.h"
#include "GameLogic/Module/PoisonedBehavior.h"
#include "GameLogic/Module/FlammableUpdate.h"
#include "GameLogic/Module/SpecialPowerUpdateModule.h"
#include "Common/SpecialPower.h"
#include "GameLogic/Weapon.h"
#include "GameLogic/Module/ContainModule.h"
#include "GameLogic/Module/AutoHealBehavior.h"
#include "GameLogic/Module/SpecialPowerModule.h"
#include "GameLogic/Module/PropagandaTowerBehavior.h"
#include "GameLogic/Module/StealthDetectorUpdate.h"
#include "GameLogic/Module/StealthUpdate.h"
#include <math.h>
#include <ctype.h>
#include <string>

namespace
{
struct StatusPresentation
{
	const char *key;
	const char *name;
	const char *icon;
	const char *detail;
	Int disposition;
	UnsignedInt level;
};

const StatusPresentation STATUS_PRESENTATION[] =
{
	{ "HORDE", "Horde", "SSBuffHordeLocal", "Nearby infantry provide the horde bonus.", 1, 0 },
	{ "CONTINUOUS_FIRE_MEAN", "Firing acceleration", "SSAutoLoader", "Sustained firing increases the weapon's rate of fire.", 1, 0 },
	{ "CONTINUOUS_FIRE_FAST", "Firing acceleration", "SSAutoLoader", "Sustained firing increases the weapon's rate of fire.", 1, 0 },
	{ "NATIONALISM", "Nationalism", "SSNationalism", "Improved horde performance from nationalism.", 1, 0 },
	{ "DRONE_SPOTTING", "Drone spotting", "SSSpySat", "A spotting drone assists this weapon.", 1, 0 },
	{ "DEMORALIZED_OBSOLETE", "Demoralized", "SUDemoralize", "Demoralization reduces combat performance.", -1, 0 },
	{ "DEMORALIZED", "Demoralized", "SUDemoralize", "Demoralization reduces combat performance.", -1, 0 },
	{ "ENTHUSIASTIC", "Propaganda", "SNPropSpeaker", "This unit is under a propaganda effect.", 1, 0 },
	{ "SUBLIMINAL", "Enhanced propaganda", "SNTCProp", "An upgraded propaganda aura adds a further weapon damage bonus.", 1, 0 },
	{ "FANATICISM", "Fanaticism", "SSFanaticism", "Improved horde performance from fanaticism.", 1, 0 },
	{ "TARGET_FAERIE_FIRE", "Target marked", "SSSeekDestroy", "This unit has been marked for enemy weapons.", -1, 0 },
	{ "BATTLEPLAN_BOMBARDMENT", "Bombardment plan", "SSBombardment", "Bombardment battle plan is applied.", 1, 0 },
	{ "BATTLEPLAN_BOMBARDMENT_TWO", "Bombardment plan", "SSBombardment", "Bombardment battle plan is applied.", 1, 2 },
	{ "BATTLEPLAN_HOLDTHELINE", "Hold the line", "SSHoldLine", "Hold the line battle plan is applied.", 1, 0 },
	{ "BATTLEPLAN_HOLDTHELINE_TWO", "Hold the line", "SSHoldLine", "Hold the line battle plan is applied.", 1, 2 },
	{ "BATTLEPLAN_SEARCHANDDESTROY", "Search and destroy", "SSSeekDestroy", "Search and destroy battle plan is applied.", 1, 0 },
	{ "BATTLEPLAN_SEARCHANDDESTROY_TWO", "Search and destroy", "SSSeekDestroy", "Search and destroy battle plan is applied.", 1, 2 },
	{ "FRENZY_ONE", "Frenzy", "SNFrenzy03", "Temporary combat enhancement.", 1, 1 },
	{ "FRENZY_TWO", "Frenzy", "SNFrenzy03", "Temporary combat enhancement.", 1, 2 },
	{ "FRENZY_THREE", "Frenzy", "SNFrenzy03", "Temporary combat enhancement.", 1, 3 },
	{ "FRENZY_FOUR", "Frenzy", "SNFrenzy03", "Temporary combat enhancement.", 1, 4 },
	{ "FRENZY_FIVE", "Frenzy", "SNFrenzy03", "Temporary combat enhancement.", 1, 5 },
	{ "DEMORALIZED_ONE", "Demoralized", "SUDemoralize", "Demoralization reduces combat performance.", -1, 1 },
	{ "DEMORALIZED_TWO", "Demoralized", "SUDemoralize", "Demoralization reduces combat performance.", -1, 2 },
	{ "DEMORALIZED_THREE", "Demoralized", "SUDemoralize", "Demoralization reduces combat performance.", -1, 3 },
	{ "TARGET_PAINT_ONE", "Target marked", "SSSeekDestroy", "This unit has been marked for enemy weapons.", -1, 1 },
	{ "TARGET_PAINT_TWO", "Target marked", "SSSeekDestroy", "This unit has been marked for enemy weapons.", -1, 2 },
	{ "TARGET_PAINT_THREE", "Target marked", "SSSeekDestroy", "This unit has been marked for enemy weapons.", -1, 3 },
	{ "CRYO_ONE", "Cryogenic slow", "SSStatusFrozenLocal", "Cryogenic effects reduce this unit's performance.", -1, 1 },
	{ "CRYO_TWO", "Cryogenic slow", "SSStatusFrozenLocal", "Cryogenic effects reduce this unit's performance.", -1, 2 },
	{ "CRYO_THREE", "Cryogenic slow", "SSStatusFrozenLocal", "Cryogenic effects reduce this unit's performance.", -1, 3 },
	{ "DISABLED_HACKED", "Hacked", "SSVehicleHack", "Enemy hacking disables this unit.", -1, 0 },
	{ "DISABLED_EMP", "EMP", "SSEMP", "Electromagnetic disruption disables this unit.", -1, 0 },
	{ "DISABLED_PARALYZED", "Paralyzed", "SASaturnStun", "The unit is temporarily unable to act.", -1, 0 },
	{ "DISABLED_AWESTRUCK", "Awestruck", "SASaturnStun", "The unit is temporarily unable to act.", -1, 0 },
	{ "DISABLED_BRAINWASHED", "Mind controlled", "SSBLCapture", "Control of this unit is disrupted.", -1, 0 },
	{ "DISABLED_SUBDUED", "Subdued", "SASaturnStun", "The unit is temporarily unable to act.", -1, 0 },
	{ "DISABLED_CHRONO", "Chrono disruption", "SATeleport", "A chrono effect suspends this unit.", -1, 0 },
	{ "DISABLED_FROZEN", "Frozen", "SSStatusFrozenLocal", "Cryogenic effects reduce this unit's performance.", -1, 0 },
	{ "Poison", "Poisoned", "SSFireToxin", "Poison continues to damage this unit.", -1, 0 },
	{ "Burning", "Burning", "SSBlackNapalm", "Fire continues to damage this unit.", -1, 0 },
	{ "Stealth", "Stealth", "SUcamo", "The unit is concealed unless detected.", 1, 0 },
	{ "Detected", "Detected", "SUcamo", "Stealth detection reveals this unit.", -1, 0 },
	{ "SupW_BuffForceShieldOne", "Force-field slow", "SAActivateShield", "The force field restricts movement.", -1, 0 },
	{ "SupW_BuffCryoBombSlow", "Cryogenic slow", "SSStatusFrozenLocal", "Cryogenic effects reduce this unit's performance.", -1, 0 },
	{ "AFLAME", "Burning", "SSBlackNapalm", "Fire continues to damage this unit.", -1, 0 },
	{ "POISONED", "Poisoned", "SSFireToxin", "Poison continues to damage this unit.", -1, 0 },
};


AsciiString readableName(const char *raw)
{
	if (raw && strncmp(raw, "DISABLED_", 9) == 0)
	{
		raw += 9;
	}
	if (raw && strcmp(raw, "EMP") == 0)
	{
		return AsciiString("EMP");
	}
	if (raw && strcmp(raw, "SupW_BuffCryoBombSlow") == 0)
	{
		return AsciiString("Cryo bomb slow");
	}
	if (raw && strcmp(raw, "SupW_BuffForceShieldOne") == 0)
	{
		return AsciiString("Force shield slow");
	}
	std::string text = raw ? raw : "Effect";
	for (size_t i = 0; i < text.size(); ++i)
	{
		if (text[i] == '_')
		{
			text[i] = ' ';
		}
		if (i > 0 && text[i - 1] != ' ')
		{
			text[i] = (char)tolower((unsigned char)text[i]);
		}
	}
	return AsciiString(text.c_str());
}

Int bonusDisposition(WeaponBonusConditionType type, Bool against)
{
	const char *name = WeaponBonusConditionFlags::getNameFromSingleBit(type);
	if (name && strstr(name, "DEMORALIZED"))
	{
		return -1;
	}
	if (against || (type >= WEAPONBONUSCONDITION_DEMORALIZED_ONE && type <= WEAPONBONUSCONDITION_CRYO_THREE) ||
		type == WEAPONBONUSCONDITION_TARGET_FAERIE_FIRE)
	{
		return -1;
	}
	if (strncmp(name, "SOLO_", 5) == 0 || (type >= WEAPONBONUSCONDITION_EXTRA1 && type <= WEAPONBONUSCONDITION_EXTRA8))
	{
		return 0;
	}
	return 1;
}

void addEffect(std::vector<UnitStatusInfo> &effects, const char *key, const char *name, Int disposition,
	UnsignedInt expiry = 0, UnsignedInt duration = 0, UnsignedInt stacks = 1, ObjectID source = INVALID_ID, const char *icon = "")
{
	if (strcmp(key, "DISABLED_HELD") == 0 || strcmp(key, "CONTAINED") == 0)
	{
		return;
	}

	UnitStatusInfo item;
	item.key = key;
	item.name = readableName(name);
	item.disposition = disposition;
	const UnsignedInt now = TheGameLogic->getFrame();
	item.remainingFrames = expiry > now && expiry != FOREVER ? expiry - now : 0;
	item.durationFrames = duration;
	item.stacks = stacks;
	item.source = source;
	item.icon = icon;
	const char *lookup = strncmp(key, "Against", 7) == 0 ? key + 7 : key;
	for (size_t i = 0; i < ARRAY_SIZE(STATUS_PRESENTATION); ++i)
	{
		const StatusPresentation &presentation = STATUS_PRESENTATION[i];
		if (strcmp(lookup, presentation.key) == 0)
		{
			if (!name || !*name || strcmp(name, key) == 0 || strcmp(name, lookup) == 0)
			{
				item.name = presentation.name;
			}
			if (item.icon.isEmpty())
			{
				item.icon = presentation.icon;
			}
			item.detail = presentation.detail;
			if (!item.disposition)
			{
				item.disposition = presentation.disposition;
			}
			item.level = presentation.level;
			break;
		}
	}
	if (item.icon.isEmpty() || item.disposition == 0)
	{
		return;
	}

	effects.push_back(item);
}
}

void collectStatusCatalog(std::vector<UnitStatusInfo> &effects)
{
	effects.clear();
	for (size_t i = 0; i < ARRAY_SIZE(STATUS_PRESENTATION); ++i)
	{
		UnitStatusInfo item;
		item.key = STATUS_PRESENTATION[i].key;
		item.name = STATUS_PRESENTATION[i].name;
		item.icon = STATUS_PRESENTATION[i].icon;
		item.detail = STATUS_PRESENTATION[i].detail;
		item.level = STATUS_PRESENTATION[i].level;
		item.disposition = STATUS_PRESENTATION[i].disposition;
		effects.push_back(item);
	}
}

void collectUnitStatuses(Object *object, std::vector<UnitStatusInfo> &effects)
{
	effects.clear();
	if (!object || object->isEffectivelyDead())
	{
		return;
	}
	const UnsignedInt now = TheGameLogic->getFrame();
	WeaponBonusConditionFlags covered, coveredAgainst;
	const BuffEffectHelper *buffs = object->getBuffEffectHelper();
	if (buffs)
	{
		const std::vector<BuffEffectTracker> &active = buffs->getActiveEffects();
		for (size_t i = 0; i < active.size(); ++i)
		{
			const BuffEffectTracker &buff = active[i];
			if (!buff.m_isActive || !buff.m_template || buff.m_frameToRemove <= now)
			{
				continue;
			}
			const BuffTemplate *data = buff.m_template;
			Int disposition = data->getDisplayDisposition();
			const WeaponBonusConditionType bonus = data->getWeaponBonusType();
			const WeaponBonusConditionType against = data->getWeaponBonusTypeAgainst();
			if (bonus != WEAPONBONUSCONDITION_INVALID)
			{
				covered.set(bonus);
				if (!disposition)
				{
					disposition = bonusDisposition(bonus, FALSE);
				}
			}
			if (against != WEAPONBONUSCONDITION_INVALID)
			{
				coveredAgainst.set(against);
				if (!disposition)
				{
					disposition = -1;
				}
			}
			addEffect(effects, data->getName().str(), data->getDisplayName().str(), disposition, buff.m_frameToRemove,
				buff.m_frameToRemove - buff.m_frameCreated, buff.m_numStacks, buff.m_sourceID, data->getDisplayIcon().str());
		}
	}
	for (Int i = 0; i < DISABLED_COUNT; ++i)
	{
		const DisabledType type = (DisabledType)i;
		if (object->isDisabledByType(type))
		{
			const char *name = DisabledMaskType::getNameFromSingleBit(i);
			addEffect(effects, name, name, type == DISABLED_FREEFALL ? 0 : -1, object->getDisabledUntil(type), object->getDisabledDuration(type));
		}
	}
	const TempWeaponBonusHelper *temp = object->getTempWeaponBonusHelper();
	for (Int i = 0; i < WEAPONBONUSCONDITION_COUNT; ++i)
	{
		const WeaponBonusConditionType type = (WeaponBonusConditionType)i;
		const char *name = WeaponBonusConditionFlags::getNameFromSingleBit(i);
		if (object->testWeaponBonusCondition(type) && !covered.test(i))
		{
			const UnsignedInt expiry = temp && temp->getBonus() == type ? temp->getExpiryFrame() : 0;
			addEffect(effects, name, name, bonusDisposition(type, FALSE), expiry, expiry ? temp->getDurationFrames() : 0);
		}
		if (object->getWeaponBonusConditionAgainst().test(i) && !coveredAgainst.test(i))
		{
			AsciiString key; key.format("Against%s", name);
			addEffect(effects, key.str(), name, -1);
		}
	}
	const StatusDamageHelper *status = object->getStatusDamageHelper();
	if (status && status->getStatus() != OBJECT_STATUS_NONE && status->getExpiryFrame() > now && object->testStatus(status->getStatus()))
	{
		const char *name = ObjectStatusMaskType::getNameFromSingleBit(status->getStatus());
		addEffect(effects, name, name, -1, status->getExpiryFrame(), status->getDurationFrames());
	}
	const PoisonedBehavior *poison = static_cast<const PoisonedBehavior *>(object->findUpdateModule(NAMEKEY("PoisonedBehavior")));
	if (poison && poison->getPoisonExpiryFrame() > now)
	{
		addEffect(effects, "Poison", "Poison", -1, poison->getPoisonExpiryFrame(), poison->getPoisonDuration());
	}
	const FlammableUpdate *fire = static_cast<const FlammableUpdate *>(object->findUpdateModule(NAMEKEY("FlammableUpdate")));
	if (object->testStatus(OBJECT_STATUS_AFLAME))
	{
		addEffect(effects, "Burning", "Burning", -1, fire ? fire->getFlameExpiryFrame() : 0, fire ? fire->getFlameDuration() : 0);
	}
	const StealthUpdate *stealth = object->getStealth();
	UnsignedInt stealthRemaining = 0, stealthDuration = 0;
	if (stealth)
	{
		stealth->getTemporaryPresentation(stealthRemaining, stealthDuration);
	}
	if (stealthRemaining)
	{
		addEffect(effects, "Stealth", "Stealth", 1, now + stealthRemaining, stealthDuration);
	}
	else if (object->testStatus(OBJECT_STATUS_STEALTHED))
	{
		addEffect(effects, "Stealth", "Stealth", 1);
	}
	if (object->testStatus(OBJECT_STATUS_DETECTED))
	{
		addEffect(effects, "Detected", "Detected", -1, stealth ? stealth->getDetectionExpiry() : 0, stealth ? stealth->getDetectionDuration() : 0);
	}
}

namespace
{
Bool activeRangeUpgrade(const UpgradeMuxData &data, const Player *player)
{
	UpgradeMaskType activation, conflicting, completed;
	data.getUpgradeActivationMasks(activation, conflicting);
	if (player)
	{
		completed = player->getCompletedUpgradeMask();
	}
	return activation.any() && completed.testForNone(conflicting) &&
		(data.m_requiresAllTriggers ? completed.testForAll(activation) : completed.testForAny(activation));
}

Bool combatRangeWeapon(const WeaponTemplate *weapon)
{
	if (!weapon || !IsHealthDamagingDamage(weapon->getDamageType()) ||
		weapon->getDamageType() == DAMAGE_HEALING || weapon->getDamageType() == DAMAGE_HAZARD_CLEANUP ||
		weapon->getDamageType() == DAMAGE_DISARM || weapon->getDamageType() == DAMAGE_DEPLOY ||
		!(weapon->getAffectsMask() & WEAPON_AFFECTS_ENEMIES))
	{
		return FALSE;
	}
	const WeaponBonus bonus;
	return weapon->getPrimaryDamage(bonus) > 0.0f || weapon->getSecondaryDamage(bonus) > 0.0f;
}

void addRange(std::vector<UnitRangeInfo> &ranges, const char *name, Real radius, Int kind)
{
	if (radius <= 0.0f || radius >= 10000.0f)
	{
		return;
	}
	for (size_t i = 0; i < ranges.size(); ++i)
	{
		if (ranges[i].kind == kind && fabs(ranges[i].radius - radius) < 0.1f)
		{
			return;
		}
	}
	ranges.push_back(UnitRangeInfo(name, radius, kind));
}
}

Real getUnitAttackRadius(const Object *object, Int depth)
{
	if (!object || object->isEffectivelyDead() || depth > 8)
	{
		return 0.0f;
	}
	Real radius = 0.0f;
	const WeaponBonus baseBonus;
	for (Int i = 0; i < WEAPONSLOT_COUNT; ++i)
	{
		const WeaponSlotType slot = (WeaponSlotType)i;
		const Weapon *weapon = object->getWeaponInWeaponSlot(slot);
		const UnsignedInt sources = object->getWeaponInWeaponSlotCommandSourceMask(slot);
		if (!weapon || (sources & ((1 << CMD_FROM_PLAYER) | CMD_DEFAULT_SWITCH_WEAPON)) == 0 ||
			!combatRangeWeapon(weapon->getTemplate()))
		{
			continue;
		}
		radius = __max(radius, weapon->getAttackRange(object));
	}
	const ContainModuleInterface *contain = object->getContain();
	const ContainedItemsList *passengers = contain ? contain->getContainedItemsList() : nullptr;
	if (passengers)
	{
		for (ContainedItemsList::const_iterator it = passengers->begin(); it != passengers->end(); ++it)
		{
			if (contain->isPassengerAllowedToFire((*it)->getID()))
			{
				radius = __max(radius, getUnitAttackRadius(*it, depth + 1));
			}
		}
	}
	const ContainedItemsList *addOns = contain ? contain->getAddOnList() : nullptr;
	if (addOns)
	{
		for (ContainedItemsList::const_iterator it = addOns->begin(); it != addOns->end(); ++it)
		{
			radius = __max(radius, getUnitAttackRadius(*it, depth + 1));
		}
	}
	return radius;
}

void collectTemplateRanges(const ThingTemplate *thing, std::vector<UnitRangeInfo> &ranges, const Object *object, const Player *player)
{
	if (!thing)
	{
		return;
	}
	const ModuleInfo &modules = thing->getBehaviorModuleInfo();
	WeaponSetFlags flags;
	if (object)
	{
		flags = object->getWeaponSetFlags();
		player = object->getControllingPlayer();
	}
	else
	{
		for (Int i = 0; i < modules.getCount(); ++i)
		{
			if (modules.getNthName(i) != "WeaponSetUpgrade")
			{
				continue;
			}
			const WeaponSetUpgradeModuleData *data = static_cast<const WeaponSetUpgradeModuleData *>(modules.getNthData(i));
			if (!activeRangeUpgrade(data->m_upgradeMuxData, player))
			{
				continue;
			}
			if (data->m_weaponSetFlag > WEAPONSET_NONE)
			{
				flags.set(data->m_weaponSetFlag);
			}
			for (Int j = 0; j < WEAPONSET_COUNT; ++j)
			{
				if (data->m_weaponSetFlagsToClear.test((WeaponSetType)j))
				{
					flags.clear((WeaponSetType)j);
				}
			}
		}
	}
	const WeaponTemplateSet *set = thing->findWeaponTemplateSet(flags);
	for (Int i = 0; set && i < WEAPONSLOT_COUNT; ++i)
	{
		const WeaponTemplate *weapon = set->getNth((WeaponSlotType)i);
		if (combatRangeWeapon(weapon))
		{
			addRange(ranges, "Attack range", weapon->getUnmodifiedAttackRange(), 0);
		}
	}
	for (Int i = 0; i < modules.getCount(); ++i)
	{
		if (modules.getNthName(i) == "PropagandaTowerBehavior")
		{
			const PropagandaTowerBehaviorModuleData *data = static_cast<const PropagandaTowerBehaviorModuleData *>(modules.getNthData(i));
			addRange(ranges, "Propaganda aura", data->m_scanRadius, 4);
		}
		else if (modules.getNthName(i) == "AutoHealBehavior")
		{
			const AutoHealBehaviorModuleData *data = static_cast<const AutoHealBehaviorModuleData *>(modules.getNthData(i));
			if (!data->m_affectsWholePlayer && (data->m_initiallyActive || activeRangeUpgrade(data->m_upgradeMuxData, player)))
			{
				addRange(ranges, "Healing aura", data->m_radius, 5);
			}
		}
	}
}

void collectUnitRanges(Object *object, std::vector<UnitRangeInfo> &ranges)
{
	ranges.clear();
	if (!object || object->isEffectivelyDead())
	{
		return;
	}
	const WeaponBonus baseBonus;
	for (Int i = 0; i < WEAPONSLOT_COUNT; ++i)
	{
		const Weapon *weapon = object->getWeaponInWeaponSlot((WeaponSlotType)i);
		if (!weapon || !combatRangeWeapon(weapon->getTemplate()))
		{
			continue;
		}
		addRange(ranges, "Attack range", weapon->getAttackRange(object), 0);
		addRange(ranges, "Minimum range", weapon->getTemplate()->getMinimumAttackRange(), 1);
	}
	addRange(ranges, "Vision", object->getShroudClearingRange(), 2);
	DisabledMaskType blocked = MAKE_DISABLED_MASK(DISABLED_HELD);
	FLIP_DISABLEDMASK(blocked);
	if (TEST_DISABLEDMASK_ANY(object->getDisabledFlags(), blocked))
	{
		return;
	}
	for (BehaviorModule **module = object->getBehaviorModules(); module && *module; ++module)
	{
		if ((*module)->getModuleNameKey() == NAMEKEY("StealthDetectorUpdate"))
		{
			const StealthDetectorUpdate *detector = static_cast<const StealthDetectorUpdate *>(*module);
			const Real radius = detector->getPresentationRadius();
			if (radius >= 0.0f)
			{
				addRange(ranges, "Stealth detection", radius > 0.0f ? radius : object->getVisionRange(), 3);
			}
		}
		else if ((*module)->getModuleNameKey() == NAMEKEY("PropagandaTowerBehavior"))
		{
#if RETAIL_COMPATIBLE_CRC
			if (object->getContainedBy() && object->getContainedBy()->getContainedBy())
#else
			if (object->getEnclosingContainedBy())
#endif
			{
				continue;
			}
			const PropagandaTowerBehavior *tower = static_cast<const PropagandaTowerBehavior *>(*module);
			addRange(ranges, "Propaganda aura", tower->getPresentationRadius(), 4);
		}
		else if ((*module)->getModuleNameKey() == NAMEKEY("AutoHealBehavior"))
		{
			const AutoHealBehavior *healing = static_cast<const AutoHealBehavior *>(*module);
			addRange(ranges, "Healing aura", healing->getPresentationRadius(), 5);
		}
	}
}

void collectAbilityRanges(Object *object, const SpecialPowerTemplate *power, std::vector<UnitRangeInfo> &ranges)
{
	if (!object || !power)
	{
		return;
	}
	for (BehaviorModule **module = object->getBehaviorModules(); module && *module; ++module)
	{
		const SpecialPowerUpdateInterface *ability = (*module)->getSpecialPowerUpdateInterface();
		if (ability)
		{
			addRange(ranges, "Ability cast range", ability->getPresentationRange(power), 6);
		}
	}
	for (BehaviorModule **module = object->getBehaviorModules(); module && *module; ++module)
	{
		const SpecialPowerModuleInterface *ability = (*module)->getSpecialPower();
		if (ability && ability->isModuleForPower(power))
		{
			addRange(ranges, "Ability effect radius", power->getRadiusCursorRadius(), 7);
			break;
		}
	}
}

Bool getUnitActivity(Object *object, UnitActivityInfo &activity)
{
	activity = UnitActivityInfo();
	if (!object || object->isEffectivelyDead())
	{
		return FALSE;
	}
	for (BehaviorModule **module = object->getBehaviorModules(); module && *module; ++module)
	{
		const SpecialPowerUpdateInterface *power = (*module)->getSpecialPowerUpdateInterface();
		if (power && power->getActivityProgress(activity))
		{
			return TRUE;
		}
	}
	return FALSE;
}
