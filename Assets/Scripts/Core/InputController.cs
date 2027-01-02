using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.TextCore.Text;
using UnityTemplateProjects;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Assets.Scripts.Bases;
using Assets.Scripts.Utils;
using Assets.Scripts.Core.Inventory;
using Assets.Scripts.Stuff;

namespace Assets.Scripts.Core
{
    // Vstup hrace za jeden fyzikalni krok. Pojmenovano podle akci, ne podle klaves.
    // Level signal (*Held, osy) hranici Update/FixedUpdate snese, pri predani snimku se nenuluje.
    // Hrana (*Pressed/*Released, pozadavky, akumulatory) ne: pri vysokem fps by ji dalsi
    // Update prepsal, pri nizkem by probehla vickrat. Proto se akumuluje pres |= a nuluje
    // ji az predani snimku. Parametry hrany se zachyti v okamziku hrany.
    public struct PlayerInput
    {
        public Vector2 MoveAxes;
        public bool CatchHeld;                  // prave tlacitko / C
        public bool ThrowHeld;                  // R
        public bool PickupHeld;                 // E
        public bool ZMoveHeld;                  // Ctrl
        public bool SlowHeld;                   // Shift

        public bool PickupPressed;              // E
        public bool PickupReleased;
        public bool ThrowPressed;               // R
        public bool ThrowReleased;
        public bool PrimaryPressed;             // leve tlacitko mysi, mimo GUI
        public bool PrimaryReleased;
        public bool PrimaryPressedWithPickup;   // stav E v okamziku kliknuti
        public ActionKind PrimaryKind;          // komu klik patri, plati jen s PrimaryPressed
        public Label PrimaryTarget;             // objekt, kteremu klik patri (ITargetAction); mohl mezitim zaniknout
        public Ray PrimaryRay;                  // mysi paprsek v okamziku kliknuti
        public bool JumpPressed;
        public float JumpPressTime;             // plati jen s JumpPressed
        public int InventorySlot;               // klavesy 0-9, 0 = zadny
        public Label InventoryKey;              // klik v InventoryVisualizer
        public bool ShitPressed;                // tlacitko "Ulev si" v HUD
        public bool SleepTogglePressed;         // tlacitko "Spat" v HUD, cte ho InputController (ne postava)
        public Base StayInBase;                 // tlacitko "Zustat v zakladne" v menu baze, cte ho InputController
        public Character3 ReleaseFromBase;      // dvojklik na postavu v menu baze, cte ho InputController
        public Vector2 HoldAdjustShift;        // pohyb mysi kolmo na holdTarget, pro ItemAdjust
        public bool MoveModeTogglePressed;      // TEST MoveMode (smazat) - G

        public void ClearEdges()
        {
            MoveModeTogglePressed = false;      // TEST MoveMode (smazat)
            PickupPressed = false;
            PickupReleased = false;
            ThrowPressed = false;
            ThrowReleased = false;
            PrimaryPressed = false;
            PrimaryKind = ActionKind.Default;
            PrimaryTarget = null;
            PrimaryReleased = false;
            JumpPressed = false;
            InventorySlot = 0;
            InventoryKey = null;
            ShitPressed = false;
            SleepTogglePressed = false;
            StayInBase = null;
            ReleaseFromBase = null;
            HoldAdjustShift = Vector2.zero;
        }
    }

    public class InputController : MonoBehaviour, IActiveObject
    {
        public bool PendingRemove { get; set; }
        public SimpleCameraController Camera;
        public ThrowController ThrowController;

        // Markery zarovnane na bunky, kterymi mire drzeny IHandAimer (DirtBuilder).
        // Scenove objekty, defaultne neaktivni. Vybira se pres PlayerAction.SetMarker, rozsviti ho PresentAction.
        public Transform CellMarkerGreen;
        public Transform CellMarkerRed;
        private Transform activeMarker;

        private readonly PlayerAction action = new();       // co udela pristi klik, plati jeden snimek
        private readonly PlayerAction recheck = new();      // pro opakovany test ve FixedUpdate, nekresli se
        private readonly List<Label> picked = new();
        private readonly InteractAction interactAction = new();

        public MousePicker MousePicker { get; } = new();

        private readonly ControlGroup<Character3> characters = new();       // bez postav, ktere jsou v bazi
        private readonly ControlGroup<Base> bases = new();

        // Mysi paprsek vzorkovany v GameUpdate. Uklada se i pozice kamery v okamziku vzorku:
        // GetMousePosOnZPlane z te dvojice rekonstruuje smer paprsku, a kdyby cetl pozici
        // kamery zive, michal by smer z jednoho framu s pozici z jineho.
        private Vector3 mousePosInWord;
        private Vector3 mouseRayOrigin;
        private bool mouseSampled;

        // Vstupni buffer: SampleInput (Update) plni pending, GameFixedUpdate ho preda jako
        // frame - jeden snimek pro cely fixed krok, at nezalezi na tom, kdo ho cte a kdy.
        private PlayerInput pending;
        private PlayerInput frame;

        public List<Character3> Characters => characters.Items;
        public List<Base> Bases => bases.Items;

        /// <summary>Naposledy vybrana baze. Null jen kdyz zadna neni.</summary>
        public Base PrimaryBase => bases.Current;

        /// <summary>Prave ovladany objekt, nebo null. Meni ho jen Control.</summary>
        public IControllable Controlled { get; private set; }

        // Null, kdyz se ovlada neco jineho. Bez Character vstup do sveta nikdo neprecte.
        public Character3 Character => Controlled as Character3;
        public Base ControlledBase => Controlled as Base;

        /// <summary>Smi hrac prepnout na jinou postavu nebo bazi?</summary>
        public bool CanSwitchControl => !Game.Instance.FastMode && !Game.Instance.IsSystemPaused;

        public ref readonly PlayerInput Frame => ref frame;

        /// <summary>Jedine misto, ktere prepina ovladani. Null = neovlada se nic.</summary>
        public void Control(IControllable target)
        {
            if (Controlled == target || target != null && !CanControl(target))
                return;

            DropInputEdges();
            Controlled?.DeactivateInput();
            Controlled = target;

            var hud = Game.Instance.Hud;
            hud.CloseBaseMenu();
            if (!Character)
                hud.SetupInventory(null);
            if (target == null)
                return;

            if (Character)
                characters.Select(Character);
            else if (ControlledBase)
                bases.Select(ControlledBase);

            Camera.PairWith(target.CameraAnchor, target.CameraPosition);
            target.ActivateInput(this);
            Game.Instance.TrySwitchWorlds(target.ActiveMap.Id);
        }

        // Ikona v HUD muze do prekresleni drzet objekt, ktery mezitim zanikl nebo odesel do baze.
        private bool CanControl(IControllable target) => target switch
        {
            Character3 character => Characters.Contains(character),
            Base pylon => Bases.Contains(pylon),
            _ => false,
        };

        /// <summary>Tab.</summary>
        public void ControlNext() => Control(GetNextControlled());

        // Cyklus: vsechny postavy, pak primarni baze. Neni-li kam, zustane, co je.
        private IControllable GetNextControlled()
        {
            if (Controlled == null)
                return (IControllable)characters.Current ?? bases.Current;

            if (Character)
            {
                var next = (IControllable)characters.NextAfter(Character) ?? bases.Current;
                if (next != null)
                    return next;
            }
            return characters.First ?? Controlled;
        }

        /// <summary>Zpet na naposledy ovladanou postavu. Neni-li zadna volna, zustane, co je.</summary>
        public void ReturnToCharacter() => Control(characters.Current ?? Controlled);

        internal void ControlCharacterInSelectedMap()
        {
            foreach (var character in characters.Items)
            {
                if (character.ActiveMap == Game.Instance.MapWorlds.SelectedMap)
                {
                    Control(character);
                    break;
                }
            }
        }

        public void AddCharacter(Character3 character)
        {
            characters.Add(character);
            Game.Instance.Hud.InvalidateStatusRow();
        }

        // Po ovladane postave se na jinou samo neprepina, ceka se na hrace.
        public void RemoveCharacter(Character3 character)
        {
            if (!characters.Remove(character))
                return;
            if (Character == character)
                Control(null);
            Game.Instance.Hud.InvalidateStatusRow();
        }

        public void AddBase(Base pylon)
        {
            bases.Add(pylon);
            Game.Instance.Hud.InvalidateStatusRow();
        }

        /// <summary>Baze zanika. Jeji postavy uz musi byt zpatky v characters.</summary>
        public void RemoveBase(Base pylon)
        {
            if (!bases.Remove(pylon))
                return;
            Game.Instance.Hud.CloseBaseMenu(pylon);
            if (ControlledBase == pylon)
                Control(characters.Current);
            Game.Instance.Hud.InvalidateStatusRow();
        }

        /// <summary>Postava klikla na pylon: jen menu, ovladani ji zustava.</summary>
        internal void InteractWithBase(Base pylon)
        {
            bases.Select(pylon);
            Game.Instance.Hud.OpenBaseMenuByCharacter(pylon);
        }

        private void StayInBase(Base pylon)
        {
            if (!Bases.Contains(pylon))
                return;     // mezitim zanikla
            var character = Character;
            if (!pylon.TryFindBedFor(character, out var place, out var problem))
            {
                character.Announce(problem, AnnounceStyle.Warning);
                return;
            }
            Control(pylon);
            pylon.AddCharacter(character, place);
            Game.Instance.Hud.ShowNewSleeper(character);
        }

        private void ReleaseFromBase(Character3 character)
        {
            if (!character.Placeable.HasConnectable(ConnectableType.InsideBase))
                return;     // mezitim z baze vypadla nebo zanikla
            character.Placeable.DisconnectConnectables(ConnectableType.InsideBase);     // vrati ji do characters
            character.Wake();
            Control(character);
        }

        /// <summary>Patri inventar ovladane postave? Z ciziho (spac v bazi) nejde veci pouzivat ani zahazovat.</summary>
        internal bool ControlsInventory(Inventory.Inventory inventory) => Character && Character.Inventory == inventory;

        /// <summary>Stred viditelnosti a svetla.</summary>
        internal bool TryGetFocus(out Vector3 position)
        {
            position = Controlled != null ? Controlled.Focus : default;
            return Controlled != null;
        }

        // Bezi jako prvni v Game.FixedUpdate: preda snimek vstupu pro cely fixed krok.
        // Probehne-li za frame vic fixed kroku, hrany dostane jen prvni.
        public void GameFixedUpdate()
        {
            frame = pending;
            pending.ClearEdges();

            // Spanek prepina controller, ne postava - spici postava neni v IActiveObject smycce.
            // Bezi pred smyckou objektu: usnuvsi postava tento krok uz nedostane, probuzena ano.
            if (frame.SleepTogglePressed && Character)
                Character.ToggleSleep();
            if (frame.StayInBase && Character)
                StayInBase(frame.StayInBase);
            if (frame.ReleaseFromBase)
                ReleaseFromBase(frame.ReleaseFromBase);
        }

        public void GameUpdate()
        {
            if (Game.Instance.FastMode)
            {
                // bez vstupu: vynulovat i level signaly, jinak by drzene klavesy z okamziku zapnuti platily dal.
                // Spanek jde prepinat i ve FastMode (tlacitko v HUD).
                bool sleepToggle = pending.SleepTogglePressed;
                pending = default;
                pending.SleepTogglePressed = sleepToggle;
                action.Clear();
                PresentAction();
                return;
            }

            if (Controlled != null)
                Camera.SetAbsolutePosition(Controlled.CameraPosition);

            var mousePos = Input.mousePosition;
            mousePos.z = Camera.Camera.nearClipPlane;

            mousePosInWord = Camera.Camera.ScreenToWorldPoint(mousePos);
            mouseRayOrigin = Camera.transform.position;
            mouseSampled = true;

            SampleInput();

            PresentAction();
            if (Character)
                Character.UpdateThrowMarkers();

            Game.Instance.TimeOfDay.ChangeLightVariant(IsBLightVariant());
        }

        // Jedine misto, kde se cte herni Input. Vzorkuje se i bez vybrane postavy -
        // snimek pak nikdo neprecte a hrany zahodi dalsi predani.
        private void SampleInput()
        {
            bool guiInFocus = Game.Instance.Hud.GuiInFocus;
            bool pickupHeld = Input.GetKey(KeyCode.E);

            pending.MoveAxes = new Vector2(Mathf.Clamp(Input.GetAxis("Horizontal"), -1, 1), Mathf.Clamp(Input.GetAxis("Vertical"), -1, 1));
            pending.CatchHeld = Input.GetMouseButton(1) || Input.GetKey(KeyCode.C);
            pending.ThrowHeld = Input.GetKey(KeyCode.R);
            pending.PickupHeld = pickupHeld;
            pending.ZMoveHeld = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            pending.SlowHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);

            pending.PickupPressed |= Input.GetKeyDown(KeyCode.E);
            pending.PickupReleased |= Input.GetKeyUp(KeyCode.E);
            pending.ThrowPressed |= Input.GetKeyDown(KeyCode.R);
            pending.ThrowReleased |= Input.GetKeyUp(KeyCode.R);
            pending.PrimaryReleased |= Input.GetMouseButtonUp(0);
            pending.MoveModeTogglePressed |= Input.GetKeyDown(KeyCode.G);   // TEST MoveMode (smazat)
            pending.HoldAdjustShift += new Vector2(Input.GetAxis("Mouse Y"), -Input.GetAxis("Mouse X"));

            bool primaryDown = Input.GetMouseButtonDown(0);
            bool primaryHeld = Input.GetMouseButton(0);

            // E + klik je vzdy sbirani, proto se s drzenym E nic nenabizi.
            action.Clear(GetMouseRay());
            if (!guiInFocus && !pickupHeld && (primaryDown || !primaryHeld))
                EvaluateAction();

            if (primaryDown && !guiInFocus)
            {
                pending.PrimaryPressed = true;
                pending.PrimaryPressedWithPickup = pickupHeld;
                pending.PrimaryKind = action.Kind;
                pending.PrimaryTarget = action.Target;
                pending.PrimaryRay = action.MouseRay;
            }

            if (Input.GetButtonDown("Jump"))
            {
                pending.JumpPressed = true;
                pending.JumpPressTime = Time.time;
            }

            // Klavesa 0-9 s vybranou polozkou v HUD jen priradi quick slot - to je cisty
            // inventar, provede se hned. Jinak je to pozadavek na aktivaci pro postavu.
            int slot = KeysToInventory.TestKeys();
            if (slot != 0)
            {
                var selectedKey = Game.Instance.Hud.SelectedInventoryKey;
                if (selectedKey != null)
                {
                    if (Game.Instance.Hud.IsControlledInventoryShown)
                        Character.Inventory.SetQuickSlot(slot, selectedKey);
                }
                else
                {
                    pending.InventorySlot = slot;
                }
            }
        }

        // Komu patri pristi klik: nejdriv drzena vec, pak objekt pod mysi. Kdyz si ho nikdo nezabere,
        // zustane Default a rozhodne postava (pouziti drzene veci, sbirani).
        private void EvaluateAction()
        {
            if (!Character || !Character.AcceptsAction || Game.Instance.IsUserPaused)
                return;

            Character.UpdateHandAim(action);
            if (action.Kind == ActionKind.Default)
                TryAimTargetAction(interactAction, Character, action);
        }

        // Zabere klik pro prvni objekt pod mysi, ktery targetAction prijme. Kurzor nastavuje targetAction.
        internal bool TryAimTargetAction(ITargetAction targetAction, Character3 character, PlayerAction action)
        {
            bool found = false;
            MousePicker.Find(action.MouseRay, character, targetAction.TargetKsid, picked);
            foreach (var label in picked)
            {
                if (targetAction.CanDo(label, character, action))
                {
                    action.SetTarget(label);
                    found = true;
                    break;
                }
            }
            picked.Clear();
            return found;
        }

        // Provede klik zabrany pres TryAimTarget, vola se ve fixed kroku. Od kliku se svet mohl zmenit: cil musi byt
        // porad pod paprskem kliku a souhlasit. Jinak se neprovede nic, ani jina akce.
        internal bool TryDoTargetAction(ITargetAction targetAction, Character3 character)
        {
            var target = frame.PrimaryTarget;
            if (!target)
                return false;

            MousePicker.Find(frame.PrimaryRay, character, targetAction.TargetKsid, picked);
            bool found = picked.Contains(target);
            picked.Clear();

            recheck.Clear(frame.PrimaryRay);
            bool done = found && targetAction.CanDo(target, character, recheck) && targetAction.Do(target, character);
            recheck.Clear();
            return done;
        }

        // Klik zabrany pro Interact, vola postava ve fixed kroku.
        internal void TryInteract(Character3 character) => TryDoTargetAction(interactAction, character);

        private sealed class InteractAction : ITargetAction
        {
            public Ksid TargetKsid => Ksid.Interactive;

            public bool CanDo(Label target, Character3 character, PlayerAction action)
                => target.TryGetComponent(out IInteractive interactive) && interactive.CanInteract(character, action);

            public bool Do(Label target, Character3 character)
            {
                target.GetComponent<IInteractive>().Interact(character);
                return true;
            }
        }

        // Jedine misto, ktere PlayerAction kresli: marker, obrys, popis a cenu u mysi.
        private void PresentAction()
        {
            SetActiveMarker(action.Marker);
            if (activeMarker)
                activeMarker.position = action.MarkerPosition;

            if (action.Outlined.Count > 0 || action.Previews.Count > 0)
            {
                var highlights = Game.Instance.Highlights;
                highlights.OutlineColor = action.OutlineColor;
                foreach (var label in action.Outlined)
                    highlights.Submit(label);
                foreach (var (prefab, position) in action.Previews)
                    highlights.SubmitPreview(prefab, position);
            }

            Game.Instance.Hud.ShowCursorInfo(action.Text, action.Costs);
        }

        // Klik v InventoryVisualizer - kdykoli behem framu. Provede ho postava ve fixed kroku.
        public void RequestInventoryAccess(Label key)
        {
            pending.InventoryKey = key;
        }

        // Tlacitko "Ulev si" v HUD. Provede ho postava ve fixed kroku.
        public void RequestShit()
        {
            pending.ShitPressed = true;
        }

        // Tlacitko "Spat"/"Vzbudit" v HUD. Prepne ho controller na zacatku fixed kroku.
        public void RequestSleepToggle()
        {
            pending.SleepTogglePressed = true;
        }

        // Tlacitko "Zustat v zakladne" v menu baze. Ovladana postava v ni usne, provede se na zacatku fixed kroku.
        public void RequestStayInBase(Base pylon)
        {
            if (CanSwitchControl && !Game.Instance.IsUserPaused)
                pending.StayInBase = pylon;
        }

        // Dvojklik na postavu v menu baze. Probudi se a prevezme ovladani, provede se na zacatku fixed kroku.
        public void RequestReleaseFromBase(Character3 character)
        {
            if (CanSwitchControl && !Game.Instance.IsUserPaused)
                pending.ReleaseFromBase = character;
        }

        // Rozpracovane hrany patri postave, pro kterou je hrac zmackl. Prenesene na jinou
        // by ji nechaly skocit nebo bodnout nozem, proto se pri prepnuti zahodi. Stejne tak
        // na konci pauzy hrace - fixed krok v ni nebezi a hrany by se provedly naraz.
        // Level signaly zustavaji - jsou to fyzicky drzene klavesy.
        internal void DropInputEdges()
        {
            pending.ClearEdges();
            frame.ClearEdges();
        }


        public bool IsBLightVariant()
        {
            var v = TryGetFocus(out var focus) ? focus.XY() : Camera.transform.position.XY();
            return Game.Instance.MapWorlds.SelectedMap.LightVariantMap.Find(v.x, v.y);
        }

        // Rozsviti zadany marker a zhasne ten predchozi. null = zadny marker.
        private void SetActiveMarker(Transform marker)
        {
            if (activeMarker == marker)
                return;
            if (activeMarker)
                activeMarker.gameObject.SetActive(false);
            activeMarker = marker;
            if (activeMarker)
                activeMarker.gameObject.SetActive(true);
        }

        // Kam mysi paprsek protne rovinu Z. Cte se i z GameFixedUpdate, proto stavi
        // na vzorku z posledniho GameUpdate, ne na zive pozici kamery.
        public Vector3 GetMousePosOnZPlane(float z)
        {
            // Prvni fyzikalni krok po odpauzovani muze predbehnout prvni GameUpdate.
            // Bez fallbacku by paprsek mel nulovou delku a vratil NaN do fyziky.
            Vector3 cameraPos = mouseSampled ? mouseRayOrigin : Camera.transform.position;
            float koef = (z - cameraPos.z) / (mousePosInWord.z - cameraPos.z);
            float x = (mousePosInWord.x - cameraPos.x) * koef + cameraPos.x;
            float y = (mousePosInWord.y - cameraPos.y) * koef + cameraPos.y;
            return new(x, y, z);
        }

        // Mysi paprsek z kamery, ze stejneho vzorku jako GetMousePosOnZPlane.
        public Ray GetMouseRay()
        {
            Vector3 cameraPos = mouseSampled ? mouseRayOrigin : Camera.transform.position;
            return new Ray(cameraPos, mousePosInWord - cameraPos);
        }
    }
}
