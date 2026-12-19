using Assets.Scripts.Core;
using Assets.Scripts.Utils;
using UnityEngine;

namespace Assets.Scripts.Bases
{
    /// <summary>
    /// Lezici objekt s aktivnim RB se s pravdepodobnosti Settings.SpAutoConnectProbability (za sekundu)
    /// napoji na statickou fyziku, ktere se dotyka. Do SP prejde jen on, RB vazby na nem zustanou.
    /// V IActiveObject20Sec je zaregistrovany prave po dobu aktivniho RB (IHasMovingChanged).
    /// </summary>
    [RequireComponent(typeof(PlaceableSibling))]
    public class SpAutoConnects : MonoBehaviour, IHasMovingChanged, IActiveObject20Sec
    {
        public int Active20SecToken { get; set; }

        private void Awake()
        {
            // SetupSp jinak aktivni RB neodpoji a ostatni by nas nenasli jako SpNode
            if (!GetComponent<Placeable>().Ksid.IsChildOfOrEq(Ksid.SpMoving))
                Debug.LogError($"SpAutoConnects: {name} neni SpMoving");
        }

        public void MovingChanged(Placeable placeableSibling, bool moving)
        {
            if (moving)
                Game.Instance.ActivateObject(this);
            else
                Game.Instance.DeactivateObject(this);
        }

        public void GameUpdate20Sec(float dt)
        {
            var placeable = GetComponent<Placeable>();
            float probability = 1f - Mathf.Pow(1f - placeable.Settings.SpAutoConnectProbability, dt);
            if (Random.value >= probability)
                return;

            if (!placeable.HasActiveRB || !placeable.IsNonMoving || IsHeld(placeable))
                return;

            var nodes = ListPool<Placeable>.Rent();
            nodes.Add(placeable);
            new SpConnectionFinder(nodes, placeable.GetMap()).TryConnect();
            nodes.Return();
        }

        private static bool IsHeld(Placeable placeable)
        {
            var connectables = ListPool<IConnectable>.Rent();
            placeable.ParentForConnections.GetComponentsInLevel1Children(connectables);
            bool held = false;
            foreach (var c in connectables)
            {
                if (c.Type == ConnectableType.LegArm || c.Type == ConnectableType.OwnedByInventory)
                {
                    held = true;
                    break;
                }
            }
            connectables.Return();
            return held;
        }
    }
}
