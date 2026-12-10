#pragma once

#include "Common/GlobalData.h"
#include "GameLogic/GameLogic.h"

inline Bool instantLocalGameMenus()
{
    return TheGlobalData && TheGlobalData->m_smartAttackMove && TheGameLogic &&
        TheGameLogic->isInGame() && !TheGameLogic->isInShellGame();
}
