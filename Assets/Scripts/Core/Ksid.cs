using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Assets.Scripts.Core
{
    // POZOR, pridavej jen na konec, jinak rozbijes serializaci !!!
    public enum Ksid
    {
        Unknown,
        StoneBlock,
        Character,
        Catch,
        Ladder,
        SmallMonster,
        Rope,
        CharacterHolds,
        SmallMonsterHolds,
        Stone,
        SandLike,
        SandCombiner,
        StickyBomb,
        Explosive,
        ActivatesByThrow,
        Explosion,
        AffectedByExplosion,
        DamagedByExplosion,
        CausesExplosion,
        DisconnectedByCatch,
        SpFixed,
        SpMoving,
        SpNode,
        ParticleEffect,
        SpNodeOrSandCombiner,
        Light,
        InventoryItem,
        InventoryAsObj,
        HasInventory,
        Chest,
        Knife,
        HoldsAtHandle,
        ActivatesInHand,
        DamagedByImpact,
        DealsKnifeDamage,
        DamagedByKnife,
        DealsContactDamage,
        DamagedByContact,
        PoisonGas,
        HotBlock,
        Cannon,
        ActivatesCannon,
        TreeTrunk,
        TreeBranch,
        Dirt,
        BlocksTreeRoots,
        MultiActivatesByThrow,
        MultiActivatesInHand,
        JoinerGlue,
        DeepGlue,
        SpAutoConnect,
        BasicDirt,
        HasDeathOverride,
        CausesShatter,
        DirtBuilder,
        AimsInHand,
        SmallMonsterDanger,
        Monster,
        WallFollower,
        BalloonMonster,
        ButterFlyMonster,
        DamagedByFatigue,
        Fruit,
        Shit,
        GoldenGravel,
        Door,
        Interactive,
        Convertable,
        SpecialInvPickup,
        ThinWall,
        DealsHeatDamage,
        DealsPoisonDamage,
        DealsAcidDamage,
        DamagedByHeat,
        DamagedByPoison,
        DamagedByAcid,
        DamagedByAllContact,
        Grass,
        GrassLive,
        GrassCutOff,
    }

    public static class KsidX
    {
        public static bool IsChildOf(this Ksid child, Ksid parent) => Game.Instance.Ksids.IsParent(child, parent);
        public static bool IsChildOfOrEq(this Ksid child, Ksid parent) => Game.Instance.Ksids.IsParentOrEqual(child, parent);
    }
}
