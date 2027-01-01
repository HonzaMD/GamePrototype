using System.Collections.Generic;
using UnityEngine;

namespace Assets.Scripts.Core
{
    /// <summary>Co muze hrac ovladat. Prepina jen InputController.Control.</summary>
    public interface IControllable
    {
        Map.Map ActiveMap { get; }
        Transform CameraAnchor { get; }
        Vector2 CameraPosition { get; }
        /// <summary>Stred viditelnosti a svetla.</summary>
        Vector3 Focus { get; }
        void ActivateInput(InputController inputController);
        void DeactivateInput();
    }

    /// <summary>Ovladatelne objekty jednoho druhu a naposledy vybrany z nich.</summary>
    public class ControlGroup<T> where T : class, IControllable
    {
        private readonly List<T> items = new();

        public List<T> Items => items;
        public T First => items.Count > 0 ? items[0] : null;

        /// <summary>Naposledy vybrany, i kdyz se zrovna ovlada neco jineho. Null jen kdyz je skupina prazdna.</summary>
        public T Current { get; private set; }

        public void Select(T item)
        {
            Debug.Assert(items.Contains(item), "Vybirany objekt neni ve skupine");
            Current = item;
        }

        public void Add(T item)
        {
            items.Add(item);
            Current ??= item;
        }

        /// <summary>Po odebrani Current se vybere nasledujici, po poslednim prvni.</summary>
        public bool Remove(T item)
        {
            int index = items.IndexOf(item);
            if (index < 0)
                return false;
            items.RemoveAt(index);
            if (Current == item)
                Current = index < items.Count ? items[index] : First;
            return true;
        }

        /// <summary>Objekt za item. Null = item je posledni.</summary>
        public T NextAfter(T item)
        {
            int index = items.IndexOf(item) + 1;
            return index < items.Count ? items[index] : null;
        }
    }
}
