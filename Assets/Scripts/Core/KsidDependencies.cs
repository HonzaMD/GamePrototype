using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Assets.Scripts.Core
{
    class KsidDependencies : Ksids
    {
        public KsidDependencies()
            : base(new (Ksid child, Ksid parent)[]
            {
                (Ksid.Rope, Ksid.Catch),
                (Ksid.TreeTrunk, Ksid.Catch),
                (Ksid.SmallMonster, Ksid.CharacterHolds),
                (Ksid.WallFollower, Ksid.CharacterHolds),
                (Ksid.ButterFlyMonster, Ksid.CharacterHolds),
                (Ksid.InventoryItem, Ksid.CharacterHolds),
                (Ksid.Ladder, Ksid.CharacterHolds),
                (Ksid.Door, Ksid.CharacterHolds),
                (Ksid.Cannon, Ksid.CharacterHolds),
                (Ksid.GoldenGravel, Ksid.Stone),
                (Ksid.Stone, Ksid.InventoryItem),
                (Ksid.Light, Ksid.InventoryItem),
                (Ksid.StickyBomb, Ksid.InventoryItem),
                (Ksid.Shit, Ksid.InventoryItem),
                (Ksid.Chest, Ksid.InventoryItem),
                (Ksid.Knife, Ksid.InventoryItem),
                (Ksid.DirtBuilder, Ksid.InventoryItem),
                (Ksid.JoinerGlue, Ksid.InventoryItem),
                (Ksid.DeepGlue, Ksid.InventoryItem),
                (Ksid.Fruit, Ksid.InventoryItem),
                (Ksid.SpecialInvPickup, Ksid.InventoryItem),
                (Ksid.Rope, Ksid.SpecialInvPickup),
                (Ksid.TreeTrunk, Ksid.SpecialInvPickup),
                (Ksid.StickyBomb, Ksid.Explosive),
                (Ksid.DirtBuilder, Ksid.Explosive),
                (Ksid.MultiActivatesByThrow, Ksid.ActivatesByThrow),
                (Ksid.StickyBomb, Ksid.ActivatesByThrow),
                (Ksid.PoisonGas, Ksid.ActivatesByThrow),
                (Ksid.Knife, Ksid.ActivatesByThrow),
                (Ksid.JoinerGlue, Ksid.ActivatesByThrow),
                (Ksid.DeepGlue, Ksid.ActivatesByThrow),
                (Ksid.Fruit, Ksid.ActivatesByThrow),
                (Ksid.JoinerGlue, Ksid.DisconnectedByCatch),
                (Ksid.StickyBomb, Ksid.DisconnectedByCatch),
                (Ksid.Shit, Ksid.DisconnectedByCatch),
                (Ksid.Stone, Ksid.SandLike),
                (Ksid.Light, Ksid.SandLike),
                (Ksid.Knife, Ksid.SandLike),
                (Ksid.JoinerGlue, Ksid.SandLike),
                (Ksid.DeepGlue, Ksid.SandLike),

                (Ksid.Light, Ksid.DamagedByExplosion),
                (Ksid.Stone, Ksid.DamagedByExplosion),
                (Ksid.Fruit, Ksid.DamagedByExplosion),
                (Ksid.Explosive, Ksid.DamagedByExplosion),
                (Ksid.SandCombiner, Ksid.DamagedByExplosion),
                (Ksid.Monster, Ksid.DamagedByExplosion),
                (Ksid.Character, Ksid.DamagedByExplosion),
                (Ksid.Cannon, Ksid.DamagedByExplosion),
                (Ksid.JoinerGlue, Ksid.DamagedByExplosion),
                (Ksid.DeepGlue, Ksid.DamagedByExplosion),
                (Ksid.Dirt, Ksid.DamagedByExplosion),
                (Ksid.Shit, Ksid.DamagedByExplosion),
                (Ksid.DamagedByExplosion, Ksid.AffectedByExplosion),
                (Ksid.Character, Ksid.AffectedByExplosion),
                (Ksid.Rope, Ksid.AffectedByExplosion),
                (Ksid.SpMoving, Ksid.AffectedByExplosion),
                (Ksid.Knife, Ksid.AffectedByExplosion),
                (Ksid.Chest, Ksid.AffectedByExplosion),
                
                (Ksid.DamagedByExplosion, Ksid.CausesExplosion),
                (Ksid.DamagedByImpact, Ksid.CausesExplosion),
                (Ksid.DamagedByExplosion, Ksid.CausesShatter),
                (Ksid.DamagedByImpact, Ksid.CausesShatter),
                (Ksid.Explosive, Ksid.HasDeathOverride),
                (Ksid.Dirt, Ksid.HasDeathOverride),

                (Ksid.SpFixed, Ksid.SpNode),
                (Ksid.SpMoving, Ksid.SpNode),
                (Ksid.StoneBlock, Ksid.SpFixed),
                (Ksid.StoneBlock, Ksid.Dirt),
                (Ksid.BasicDirt, Ksid.Dirt),                
                (Ksid.Ladder, Ksid.SpMoving),
                (Ksid.Door, Ksid.SpMoving),
                (Ksid.Cannon, Ksid.SpMoving),
                (Ksid.TreeTrunk, Ksid.SpMoving),
                (Ksid.JoinerGlue, Ksid.SpMoving),
                (Ksid.DeepGlue, Ksid.SpMoving),
                (Ksid.HotBlock, Ksid.SpMoving),
                (Ksid.BasicDirt, Ksid.SpMoving),
                (Ksid.TreeTrunk, Ksid.BlocksTreeRoots),
                (Ksid.SpNode, Ksid.SpNodeOrSandCombiner),
                (Ksid.SandCombiner, Ksid.SpNodeOrSandCombiner),

                (Ksid.SpFixed, Ksid.SpAutoConnect),
                (Ksid.HotBlock, Ksid.SpAutoConnect),
                (Ksid.BasicDirt, Ksid.SpAutoConnect),

                (Ksid.Character, Ksid.HasInventory),
                (Ksid.Chest, Ksid.HasInventory),
                (Ksid.Chest, Ksid.InventoryAsObj),
                (Ksid.Knife, Ksid.HoldsAtHandle),
                (Ksid.DirtBuilder, Ksid.HoldsAtHandle),
                (Ksid.MultiActivatesInHand, Ksid.ActivatesInHand),
                (Ksid.Knife, Ksid.ActivatesInHand),
                (Ksid.DirtBuilder, Ksid.ActivatesInHand),
                (Ksid.Fruit, Ksid.ActivatesInHand),
                (Ksid.DirtBuilder, Ksid.AimsInHand),
                (Ksid.Fruit, Ksid.AimsInHand),

                (Ksid.Door, Ksid.Interactive),
                (Ksid.Ladder, Ksid.Convertable),

                (Ksid.Character, Ksid.DamagedByImpact),
                (Ksid.Monster, Ksid.DamagedByImpact),
                (Ksid.Light, Ksid.DamagedByImpact),
                (Ksid.Cannon, Ksid.DamagedByImpact),
                (Ksid.Dirt, Ksid.DamagedByImpact),
                (Ksid.Fruit, Ksid.DamagedByImpact),

                (Ksid.Knife, Ksid.DealsKnifeDamage),
                (Ksid.Character, Ksid.DamagedByKnife),
                (Ksid.Monster, Ksid.DamagedByKnife),

                (Ksid.Character, Ksid.DamagedByContact),
                (Ksid.Monster, Ksid.DamagedByContact),
                (Ksid.Ladder, Ksid.DamagedByContact),
                (Ksid.Chest, Ksid.DamagedByContact),
                (Ksid.PoisonGas, Ksid.DealsContactDamage),
                (Ksid.HotBlock, Ksid.DealsContactDamage),

                (Ksid.Character, Ksid.ActivatesCannon),
                (Ksid.Monster, Ksid.ActivatesCannon),
                (Ksid.Light, Ksid.ActivatesCannon),
                (Ksid.Shit, Ksid.ActivatesCannon),

                (Ksid.HotBlock, Ksid.SmallMonsterDanger),
                (Ksid.PoisonGas, Ksid.SmallMonsterDanger),

                (Ksid.SmallMonster, Ksid.Monster),
                (Ksid.WallFollower, Ksid.Monster),
                (Ksid.BalloonMonster, Ksid.Monster),
                (Ksid.ButterFlyMonster, Ksid.Monster),

                (Ksid.Ladder, Ksid.ThinWall),
                (Ksid.Door, Ksid.ThinWall),
            })
        {
        }
    }
}
