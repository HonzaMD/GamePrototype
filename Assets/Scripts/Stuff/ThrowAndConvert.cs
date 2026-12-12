using Assets.Scripts.Bases;
using Assets.Scripts.Utils;
using UnityEngine;

namespace Assets.Scripts.Stuff
{
    /// <summary>
    /// Aktivuje se hodem, pri prvnim dotyku po aktivaci se promeni v objekt z convertTo.
    /// </summary>
    [RequireComponent(typeof(PlaceableSibling))]
    public class ThrowAndConvert : MonoBehaviour, IHasCleanup, IThrowActivate, IPhysicsEvents
    {
        [SerializeField] private Placeable convertTo;

        private bool isActive;

        public Placeable ConvertTo => convertTo;

        public void Activate() => isActive = true;

        void IPhysicsEvents.OnCollisionEnter(Collision collision, Label otherLabel)
        {
            if (!isActive)
                return;
            isActive = false;

            var myPlaceable = GetComponent<Placeable>();
            var map = myPlaceable.GetMap();
            var parent = myPlaceable.LevelGroup;
            var pos = myPlaceable.transform.position;
            var velocity = myPlaceable.Velocity;

            SpawnEffect(myPlaceable);
            myPlaceable.Kill();
            var obj = convertTo.Create(parent, pos, map);
            if (obj.Rigidbody)
                obj.Rigidbody.linearVelocity = velocity;
        }

        void IPhysicsEvents.OnCollisionStay(Collision collision, Label otherLabel) { }

        public void Cleanup(bool goesToInventory) => isActive = false;

        private static void SpawnEffect(Placeable myPlaceable)
        {
            var pe = Game.Instance.PrefabsStore.ParticleEffect.CreateWithotInit(myPlaceable.LevelGroup, myPlaceable.Center3D);
            pe.Init(10);
        }
    }
}
