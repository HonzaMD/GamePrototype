using UnityEngine;

namespace Assets.Scripts.Ai
{
    // HLIDANI ZASEKNUTI - globalni stav tela, nezavisly na pravidlech (hlavne Roam, kde neni cil).
    // Kotva: kdyz prisera odejde od kotvy dal nez AiSettings.StuckRadius, kotva se presune k ni.
    // stuckTime = jak dlouho [s] se drzi v kruhu kolem kotvy, kdyz chtela jit. Pokryje stani u zdi
    // i kmitani v jame. Nuluje se jen odchodem z kruhu (nebo ResetStuck).
    // StuckFor = stuckTime bez StuckGrace (bezny pruchod kruhem s otockou u zdi) - prahy pravidel
    // pak nezavisi na rychlosti prisery ani na polomeru.
    public abstract partial class MonsterBrain
    {
        private Vector2 stuckAnchor;
        private float stuckTime;

        public float StuckFor => Mathf.Max(0, stuckTime - StuckGrace());

        // Nejhorsi pripad otocky u zdi bez zaseknuti: zed tesne pod R pred kotvou -> k ni R, zpet
        // R a ven z kruhu R = 3R. Cas obratu se zanedbava; styl se specialnim pohybem si to pretizi.
        protected virtual float StuckGrace()
            => 3 * AiSettings.StuckRadius / Mathf.Max(0.01f, StuckSpeed * directive.SpeedScale);

        // Pozadovana (ne skutecna - ta je pri zaseknuti 0) rychlost pohybu v rozkazu.
        protected virtual float StuckSpeed => MaxSpeed;

        // Kazdy fixed krok pred pravidly. Cas se scita (ne now - cas kotvy): spici prisera neni
        // na update listu, takze ji nenaroste.
        private void UpdateStuck()
        {
            // pri skoku nevzorkuje - vyska skoku by posouvala kotvu a skokan v jame by se nepoznal
            if (IsJumping)
                return;

            float r = AiSettings.StuckRadius;
            if ((Center - stuckAnchor).sqrMagnitude > r * r)
                ResetStuck();
            else if (WantsToMove())
                stuckTime += Time.fixedDeltaTime;
        }

        // Kotva = aktualni pozice, StuckFor = 0. Pravidlo, ktere zaseknuti resi, ho vola, aby
        // se hned nespustilo znovu.
        public void ResetStuck()
        {
            stuckAnchor = Center;
            stuckTime = 0;
        }

        // Stop/None/Manual = zamerne stani (spanek, zrani, animace) - cas stoji, ale nenuluje se.
        private bool WantsToMove()
            => directive.Kind is DirectiveKind.Roam or DirectiveKind.GoDirection or DirectiveKind.GoToward;

        private void DrawDebugStuck(Vector2 from)
        {
            if (StuckFor > 0)
                AiDebug.Line(from, stuckAnchor, Color.magenta);
        }
    }
}
