using System;
using UnityEngine;

namespace Assets.Scripts.Ai.Rules
{
    // Zaseknuta prisera (MonsterBrain.StuckFor) zkusi prejit do druhe roviny Z. Instantni - zamek
    // nedrzi, pohyb jede dal podle standing rozkazu (bezici nizsi pravidlo ale prerusi, pristi
    // krok zacne znovu). Kotvu resetuje vzdy, i kdyz presun nevyjde (druha rovina je plna,
    // dvoubunkove telo) - dalsi pokus az po dalsich Threshold sekundach.
    [Serializable]
    public class StuckZMoveRule : IAiRule
    {
        [Tooltip("Jak dlouho [s] musí být zaseknutá (nad běžný průchod kruhem kotvy), než zkusí přejít do druhé roviny Z.")]
        public float Threshold = 3f;

        public bool CanBeInterrupted => true;

        public bool Test(MonsterBrain brain) => brain.StuckFor > Threshold && !brain.IsJumping;

        public void Begin(MonsterBrain brain)
        {
            brain.ResetStuck();
            brain.ZMoveToOtherPlane();
        }

        public ActionStatus Tick(MonsterBrain brain) => ActionStatus.Done;
    }
}
