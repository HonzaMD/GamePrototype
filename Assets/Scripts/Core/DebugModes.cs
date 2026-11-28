using Assets.Scripts.Bases;
using UnityEngine;

namespace Assets.Scripts.Core
{
    public enum DebugMode { None, RbJoint, CellSim, Visibility, MonsterAi }

    // Debug rezimy: F8 dalsi, F9 predchozi (cykli jen mezi rezimy), obe naraz = vypnuto.
    // Zapnuty je vzdy nejvys jeden, jmeno ukazuje Hud nad FPS.
    public static class DebugModes
    {
        private const KeyCode NextKey = KeyCode.F8;
        private const KeyCode PrevKey = KeyCode.F9;
        private const DebugMode First = DebugMode.RbJoint;
        private const DebugMode Last = DebugMode.MonsterAi;

        private static readonly string[] names = { "", "Dbg RbJoint", "Dbg CellSim", "Dbg Visibility", "Dbg Monster AI" };

        public static DebugMode Mode { get; private set; }
        public static string Name => names[(int)Mode];

        // Vola se kazdy frame z Game.Update.
        public static void GameUpdate()
        {
            bool next = Input.GetKeyDown(NextKey);
            bool prev = Input.GetKeyDown(PrevKey);
            if (!next && !prev)
                return;

            if ((next || Input.GetKey(NextKey)) && (prev || Input.GetKey(PrevKey)))
                SetMode(DebugMode.None);
            else if (next)
                SetMode(Mode == DebugMode.None || Mode == Last ? First : Mode + 1);
            else
                SetMode(Mode == DebugMode.None || Mode == First ? Last : Mode - 1);
        }

        public static void SetMode(DebugMode mode)
        {
            if (mode == Mode)
                return;
            var old = Mode;
            Mode = mode;
            if (old == DebugMode.RbJoint || mode == DebugMode.RbJoint)
                RbJoint.RefreshDebugLines();
        }
    }
}
