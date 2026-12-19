using Assets.Scripts;
using Assets.Scripts.Bases;
using Assets.Scripts.Core;
using Assets.Scripts.Core.Highlight;
using Assets.Scripts.Core.Inventory;
using Assets.Scripts.Core.StaticPhysics;
using Assets.Scripts.Map;
using Assets.Scripts.Map.Visibility;
using Assets.Scripts.Utils;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using Unity.Profiling;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using UnityTemplateProjects;

public class Game : MonoBehaviour, ISerializationCallbackReceiver
{
    public static Game Instance { get; private set; }

    public InputController InputController;
    public Ksids Ksids { get; private set; }
    public SpInterface StaticPhysics { get; private set; }
    public Timer Timer;
    public GlobalTimerHandler GlobalTimerHandler;
    public ObjectPool Pool;
    public ConnectablesPool ConnectablePool;
    public PrefabsStore PrefabsStore;
    public LevelLabel OccludersRoot;
    public MapWorlds MapWorlds;
    public Transform InventoryRoot;
    public Hud Hud;
    public bool IsSystemPaused { get; private set; }      // systemova pauza (nacitani, prepnuti sveta)
    /// <summary>Pauza hrace (tlacitko v HUD): cas stoji, ovladani bezi, ale do sveta se nic nevykona.</summary>
    public bool IsUserPaused { get; private set; }
    public GameState State { get; private set; }

    public TimeOfDay TimeOfDay;
    [Tooltip("Herni cas (s) na zacatku hry; den = TimeOfDay.DayLength")]
    public float StartTime = 300;
    public float GameTime { get; private set; }
    /// <summary>Zrychleny cas (KeypadPlus); kod si muze cist a neco vypnout/zjednodusit.</summary>
    public bool FastMode => fastMode.IsOn;
    private readonly FastModeDriver fastMode = new();

    public FoodTable FoodTable;

    /// <summary>Zvyrazneni obrysem: Submit kazdy snimek, Commit vola Game na konci Update.</summary>
    public HighlightManager Highlights { get; } = new();

    private static readonly ProfilerMarker markerInput = new("MyGame.Input");
    private static readonly ProfilerMarker markerTriggers = new("MyGame.Triggers");
    private static readonly ProfilerMarker markerObjects = new("MyGame.Objects");
    private static readonly ProfilerMarker markerTimer = new("MyGame.Timer");
    private static readonly ProfilerMarker markerPeriodic = new("MyGame.Periodic");
    private static readonly ProfilerMarker markerVisibility = new("MyGame.Visibility");
    private static readonly ProfilerMarker markerCellStateTests = new("MyGame.CellStateTests");
    private static readonly ProfilerMarker markerCamera = new("MyGame.Camera");
    private static readonly ProfilerMarker markerFixedObjects = new("MyGame.FixedObjects");
    private static readonly ProfilerMarker markerFixedOnce = new("MyGame.FixedOnce");
    private static readonly ProfilerMarker markerMapRefresh = new("MyGame.MapRefresh");
    private static readonly ProfilerMarker markerSpUpdate = new("MyGame.SpUpdate");
    private static readonly ProfilerMarker markerCellSim = new("MyGame.CellSim");

    private List<Trigger> triggersNext = new();
    private List<Trigger> triggersCurrent = new();
    private readonly List<IActiveObject> activeObjects = new();
    private List<(IFixedUpdateOnce obj, int tag)> fixedUpdateCurrent = new();
    private List<(IFixedUpdateOnce obj, int tag)> fixedUpdateNext = new();
    /// <summary>Objekty s aktivnim RB promitane do mapy po kazde simulaci. Vznika v Awake (nativni pole).</summary>
    public MovingObjects MovingObjects { get; private set; }
    private readonly FpsCounter fpsCounter = new();
    private readonly GameUpdates1Sec gameUpdates1Sec;
    private readonly GameUpdates20Sec gameUpdates20Sec = new();
    private readonly VCore visibility = new();
    private const int visibilityPeriod = 10;
    private int updateTicker;
    private int fixedUpdateTicker;
    private static readonly WaitForFixedUpdate waitForFixedUpdate = new();

    private readonly Stopwatch sw = new();
    private readonly Stopwatch mapRefreshSw = new();
    private double mapRefreshTime;
    private int lastGCCount;

    public int CollisionLayaerMask { get; private set; }
    public int SmallObjsLayer { get; private set; }
    public int SmallObjsCollisionMask { get; private set; }     // vrstva SmallObjs (lano) koliduje s jinymi vrstvami nez ostatni

    public double[] UpdateTimes = new double[8];
    public double[] VisibiltyTimes = new double[6];
    public int[] VisibiltyCounters = new int[6];

    public enum GameState
    {
        Awaked,
        CreatingLevels,
        Ready,
        SwitchWorld,
    }

    public Game()
    {
        gameUpdates1Sec = new GameUpdates1Sec(fpsCounter);
    }

    public int FixedStepCounter => fixedUpdateTicker;

    void Update()
    {
        if (State != GameState.Ready)
        {
            DoSpecificStates();
            return;
        }

        sw.Restart();
        TimeSpan swStart;

        // Exit Sample  
        if (Input.GetKey(KeyCode.Escape))
        {
            Application.Quit();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#endif
        }


#if UNITY_EDITOR
        if (Input.GetKeyDown(KeyCode.BackQuote))
        {
            EditorWindow window = EditorWindow.focusedWindow;
            // Assume the game view is focused.
            window.maximized = !window.maximized;
        }
#endif

        if (!IsSystemPaused && !FastMode && Input.GetKeyDown(KeyCode.Tab))
        {
            InputController.SetNextCharacter();
        }

        if (!IsSystemPaused)
        {
            if (Input.GetKeyDown(KeyCode.KeypadPlus))
                ToggleFastMode();

            GameTime += Time.deltaTime;
            TimeOfDay.SetGameTime(GameTime);

            using (markerInput.Auto())
                InputController.GameUpdate();
            swStart = sw.Elapsed;
            // V pauze hrace bezi jen vstup, viditelnost a prezentace. Simulace stoji - i ta, ktera
            // netika podle herniho casu (1Sec smycka rozklada volani podle FPS).
            if (!IsUserPaused)
            {
                using (markerTriggers.Auto())
                    UpdateTriggers();
                UpdateTimes[1] = (sw.Elapsed - swStart).TotalMilliseconds; swStart = sw.Elapsed;
                UpdateTimes[2] = mapRefreshTime; // RefreshMapPositions ze simulaci tohoto framu
                mapRefreshTime = 0;
                using (markerObjects.Auto())
                    UpdateObjects();
                UpdateTimes[3] = (sw.Elapsed - swStart).TotalMilliseconds; swStart = sw.Elapsed;
                using (markerTimer.Auto())
                    Timer.GameUpdate();
                UpdateTimes[4] = (sw.Elapsed - swStart).TotalMilliseconds; swStart = sw.Elapsed;
                using (markerPeriodic.Auto())
                {
                    fpsCounter.GameUpdate();
                    gameUpdates1Sec.GameUpdate();
                    gameUpdates20Sec.GameUpdate();
                }
                UpdateTimes[7] = (sw.Elapsed - swStart).TotalMilliseconds; swStart = sw.Elapsed;
            }
            if (updateTicker % visibilityPeriod == 3 && InputController.Character)
            {
                // ve FastMode se vynecha jen Compute, at ProcessCellStateTests bezi ve stejnem tempu
                if (!FastMode)
                {
                    using (markerVisibility.Auto())
                        visibility.Compute(InputController.Character.ArmSphere.transform.position, MapWorlds.SelectedMap);
                    visibility.ReportDiagnostics(VisibiltyTimes, VisibiltyCounters);
                    UpdateTimes[6] = (sw.Elapsed - swStart).TotalMilliseconds;
                }
            }
            else if (!IsUserPaused)
            {
                using (markerCellStateTests.Auto())
                    MapWorlds.ProcessCellStateTests(10);
                UpdateTimes[5] = (sw.Elapsed - swStart).TotalMilliseconds;
            }
            Highlights.Commit();
            //UpdateReflectionProbes();
            updateTicker++;
        }

        DebugModes.GameUpdate(); // F8/F9 prepina debug rezimy

        if (!FastMode)
        {
            Assets.Scripts.Map.CellSims.CellSimDebug.Render(); // debug overlay cell sim
            Assets.Scripts.Ai.AiDebug.Render();                // debug cary AI

            using (markerCamera.Auto())
                InputController.Camera.GameUpdate();
        }
        
        if (fastMode.Update(GameTime))
            MovingObjects.LogStats();

        LogGC();

        sw.Stop();
        UpdateTimes[0] = sw.Elapsed.TotalMilliseconds;
    }

    private void UpdateReflectionProbes()
    {
        if (updateTicker % 7 == 2) 
        {
            var probes = MapWorlds.SelectedMap.ReflectionProbes;
            if (probes.Count > 0)
            {
                var probe = probes[(updateTicker / 7) % probes.Count].GetComponent<HDAdditionalReflectionData>();
                var v = probe.transform.position.XY();
                var probeLightVariant = MapWorlds.SelectedMap.LightVariantMap.Find(v.x, v.y);
                if (probeLightVariant == TimeOfDay.IsBLighting)
                    probe.RequestRenderNextUpdate();
            }
        }
    }

    private void LogGC()
    {
        int gcCount = GC.CollectionCount(0);
        if (lastGCCount != gcCount)
        {
            UnityEngine.Debug.Log("## GC ##");
            lastGCCount = gcCount;
        }
    }

    private void DoSpecificStates()
    {
        if (State == GameState.Awaked)
        {
            StartSystemPause();
            GameTime = StartTime;
            State = GameState.CreatingLevels;
            MapWorlds.CreateMaps(Ksids);
        }
        else if (State == GameState.CreatingLevels && !MapWorlds.IsWorking)
        {
            MapWorlds.EndInitModeForAll();
            InputController.SetCharacterInSelectedMap();
            MapWorlds.SwitchWorld(MapWorlds.SelectedMap.Id);
            State = GameState.SwitchWorld;
        }
        else if (State == GameState.SwitchWorld)
        {
            if (MapWorlds.SwitchWorldContinue())
            {
                State = GameState.Ready;
                EndSystemPause();
            }
        }
    }

    public void TrySwitchWorlds(int id)
    {
        if (id != MapWorlds.SelectedMap.Id)
        {
            MapWorlds.SwitchWorld(id);
            State = GameState.SwitchWorld;
            StartSystemPause();
        }
    }

    // Klavesa + na numericke klavesnici a tlacitko "Zrychli čas" v HUD. Zapnuti ukonci pauzu hrace.
    public void ToggleFastMode()
    {
        if (IsSystemPaused)
            return;
        if (IsUserPaused)
            EndUserPause();
        fastMode.Toggle(GameTime);
        MovingObjects.ResetStats();
    }

    // Tlacitko "Pauza" v HUD. Zastavi i zrychleny cas.
    public void ToggleUserPause()
    {
        if (IsSystemPaused)
            return;
        if (IsUserPaused)
        {
            EndUserPause();
        }
        else
        {
            fastMode.Stop();
            IsUserPaused = true;
            Time.timeScale = 0;
        }
    }

    // Hrany nasbirane v pauze (skok, klik do sveta, pohyb mysi pro ItemAdjust) by se provedly
    // naraz v prvnim fixed kroku - zahodi se.
    private void EndUserPause()
    {
        IsUserPaused = false;
        Time.timeScale = 1;
        InputController.DropInputEdges();
    }

    private void StartSystemPause()
    {
        fastMode.Stop();
        Time.timeScale = 0;
        IsSystemPaused = true;
    }

    private void EndSystemPause()
    {
        Time.timeScale = IsUserPaused ? 0 : 1;     // prepnuti sveta behem pauzy hrace (Tab) ji nesmi zrusit
        IsSystemPaused = false;
    }

    private void UpdateObjects()
    {
        int write = 0;
        for (int i = 0; i < activeObjects.Count; i++)
        {
            var o = activeObjects[i];
            if (o.PendingRemove)
            {
                o.PendingRemove = false;
                continue;
            }
            o.GameUpdate();
            activeObjects[write++] = o;
        }
        if (write < activeObjects.Count)
            activeObjects.RemoveRange(write, activeObjects.Count - write);
    }

    // Bezi po kazde Physics.Simulate (za koliznimi callbacky), takze mapa drzi pozu po posledni
    // simulaci pro ctenare v Update i FixedUpdate. Viz Docs/map-update-timing.md.
    private IEnumerator MapRefreshLoop()
    {
        while (true)
        {
            yield return waitForFixedUpdate;
            using (markerMapRefresh.Auto())
            {
                mapRefreshSw.Restart();
                MovingObjects.RefreshMapPositions();
                mapRefreshTime += mapRefreshSw.Elapsed.TotalMilliseconds;
            }
        }
    }

    private void UpdateTriggers()
    {
        (triggersCurrent, triggersNext) = (triggersNext, triggersCurrent);
        foreach (var t in triggersCurrent)
        {
            t.TriggerUpdate();
        }
        triggersCurrent.Clear();
    }

    internal void RegisterTrigger(Trigger trigger)
    {
        triggersNext.Add(trigger);
    }

    internal void ScheduleFixedUpdate(IFixedUpdateOnce o)
    {
        fixedUpdateNext.Add((o, o.ActiveTag));
    }

    public void ActivateObject(IActiveObject o)
    {
        if (o.PendingRemove)
            o.PendingRemove = false;
        else
            activeObjects.Add(o);
    }
    public void DeactivateObject(IActiveObject o) => o.PendingRemove = true;
    public void ActivateObject(IActiveObject1Sec o) => gameUpdates1Sec.Activate(o);
    public void DeactivateObject(IActiveObject1Sec o) => gameUpdates1Sec.Deactivate(o);
    public void ActivateObject(IActiveObject20Sec o) => gameUpdates20Sec.Activate(o);
    public void DeactivateObject(IActiveObject20Sec o) => gameUpdates20Sec.Deactivate(o);

    internal void AddMovingObject(Placeable p, Map map)
    {
        bool wasMoving = p.IsInMovingObjects;
        MovingObjects.Add(p, map);
        if (!wasMoving)
            p.MovingChanged(true);
    }

    internal void RemoveMovingObject(Placeable p)
    {
        if (!p.IsInMovingObjects)
            return;
        MovingObjects.Remove(p);
        p.MovingChanged(false);
    }


    private void Awake()
    {
        Instance = this;
        if (Ksids == null)
            Ksids = new KsidDependencies();
        if (StaticPhysics == null)
            StaticPhysics = new SpInterface();
        CollisionLayaerMask = LayerMask.GetMask("Default", "MovingObjs");
        SmallObjsLayer = LayerMask.NameToLayer("SmallObjs");
        SmallObjsCollisionMask = LayerMask.GetMask("Default", "SmallObjs");
        MovingObjects ??= new MovingObjects();
    }

    private void OnEnable() => StartCoroutine(MapRefreshLoop());

    private void OnDisable() => fastMode.Stop(); // vrati VSync/targetFrameRate i pri ukonceni Play mode

    private void OnDestroy()
    {
        MovingObjects?.Dispose();
        MovingObjects = null;
    }

    public void OnBeforeSerialize()
    {
    }

    public void OnAfterDeserialize()
    {
        Instance = this;
        if (Ksids == null)
            Ksids = new KsidDependencies();
    }


    void FixedUpdate()
    {
        InputController.GameFixedUpdate();
        using (markerFixedObjects.Auto())
        {
            int write = 0;
            for (int i = 0; i < activeObjects.Count; i++)
            {
                var o = activeObjects[i];
                if (o.PendingRemove)
                {
                    o.PendingRemove = false;
                    continue;
                }
                o.GameFixedUpdate();
                activeObjects[write++] = o;
            }
            if (write < activeObjects.Count)
                activeObjects.RemoveRange(write, activeObjects.Count - write);
        }

        using (markerFixedOnce.Auto())
        {
            (fixedUpdateCurrent, fixedUpdateNext) = (fixedUpdateNext, fixedUpdateCurrent);
            for (int i = 0; i < fixedUpdateCurrent.Count; i++)
            {
                var (obj, tag) = fixedUpdateCurrent[i];
                if (obj.ActiveTag == tag)
                    obj.DoFixedUpdate();
            }
            fixedUpdateCurrent.Clear();
        }

        using (markerSpUpdate.Auto())
            StaticPhysics.Update();
        
        Pool.UpdateAgeAtPhysicsUpdate();
        ConnectablePool.UpdateAgeAtPhysicsUpdate();

        var maps = MapWorlds.Maps;
        int slot = fixedUpdateTicker % 10;
        if (slot < maps.Length && maps[slot] != null)
        {
            using (markerCellSim.Auto())
                maps[slot].CellSim.Step();
        }
        fixedUpdateTicker++;
    }

    public static Map MapFromPos(float posX) => Instance.MapWorlds.MapFromPos(posX);
}