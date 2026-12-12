using Assets.Scripts.Bases;
using Assets.Scripts.Core;
using UnityEngine;

namespace Assets.Scripts.Stuff
{
    // Jidlo: aktivace v ruce = snist. Vyzivu bere z Game.FoodTable (jidlo x konzument).
    [RequireComponent(typeof(PlaceableSibling))]
    public class Consumable : MonoBehaviour, IHoldActivate, IHandAimer
    {
        // Jen popis, klik si nezabira - interakce se svetem ma prednost.
        public void UpdateAim(Character3 character, PlayerAction action)
        {
            if (Game.Instance.FoodTable.TryGet(GetComponent<PlaceableSibling>().Ksid, character.Placeable.Ksid, out _))
                action.SetText(ActionKind.Default, ActionTexts.Eat);
        }

        public void Activate(Character3 character)
        {
            var label = GetComponent<PlaceableSibling>();
            if (!Game.Instance.FoodTable.TryGet(label.Ksid, character.Placeable.Ksid, out var food))
                return;

            character.Status.Eat(food.Energy, food.Waste);
            label.Kill();
        }
    }
}
