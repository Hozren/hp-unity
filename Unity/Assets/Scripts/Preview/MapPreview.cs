using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Hp2.Actors;
using Hp2.Player;
using Hp2.Packages;
using Hp2.Cutscenes;
using Hp2.Spells;
using Hp2.Music;
using UnityEngine;

namespace Hp2.Preview
{
    public sealed class MapPreview : MonoBehaviour, Hp2.Player.IMapCheckpoint
    {
        private MapSceneContents current;
        internal (int found, int total) SecretProgress =>
            current && current.TryGetComponent<MapSecretMarkers>(out var secrets) ? secrets.Progress : (0, 0);
        private bool playCampaign;
        private CutsceneDirector director;
        private SpellInteraction spells;
        private SpellLesson lessons;
        private MapMusic music;
        private MapEventCounters counters;
        private MapDispatchers mapDispatchers;
        private MapElevators elevators;
        private MapSoundEffects soundEffects;
        private MapParticleEffects particleEffects;
        private HarryTransformation transformation;
        private MapPatrolTriggers patrolTriggers;
        private MapBoulderChase boulderChase;
        private MapMoverTouches moverTouches;
        private List<MapTransition> transitions;
        private List<MapTransitionRelay> relays;
        private List<ActorProperties> spellBookBypasses;
        private sealed class CreatureContact
        {
            internal PlacedSpellTargets Actor;
            internal bool Inside;
        }
        private readonly Dictionary<MapTransitionRelay,List<CreatureContact>> creatureContacts = new Dictionary<MapTransitionRelay,List<CreatureContact>>();
        private readonly HashSet<MapTransitionRelay> activeRelays = new HashSet<MapTransitionRelay>();
        private readonly Dictionary<MapTransitionRelay, float> nextTouch = new Dictionary<MapTransitionRelay, float>();
        private readonly Dictionary<MapTransitionRelay, float> nextRepeat = new Dictionary<MapTransitionRelay, float>();
        private readonly HashSet<string> dispatching = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<object> overlapping = new HashSet<object>();
        private readonly HashSet<MapTransitionRelay> consumed = new HashSet<MapTransitionRelay>();
        private MapTransition pending;
        private bool startsWithShotCamera;
        private bool startsWithTitles;
        internal float CheckpointCameraTimeout => startsWithTitles ? 20f : 2f;

        public CampaignState State { get; private set; }
        public string MapPath { get; private set; }
        public string StateAtLoad { get; private set; }
        public string PreviousLevelAtLoad { get; private set; }
        internal string SelectedStartAtLoad { get; private set; }
        internal T DebugSceneComponent<T>() where T : Component => current ? current.GetComponent<T>() : null;
        private string levelTravelName;
        public event Action<MapPreview> MapEntered;

        public static MapPreview Open(UnrealPackage package, bool playCampaign = false, string initialState = "GState000",
            byte[] learnedSpells = null, string objective = null, string[] beans = null, string previousLevel = null, int[] cards = null,
            Action<CampaignState> restoreState = null, string selectedStart = null)
        {
            var preview = PrepareOpen(package, out var loadRoutine, playCampaign, initialState, learnedSpells, objective,
                beans, previousLevel, cards, restoreState, selectedStart);
            try
            {
                Drive(loadRoutine);
                return preview;
            }
            catch
            {
                Destroy(preview.gameObject);
                throw;
            }
        }

        internal static MapPreview PrepareOpen(UnrealPackage package, out IEnumerator loadRoutine,
            bool playCampaign = false, string initialState = "GState000",
            byte[] learnedSpells = null, string objective = null, string[] beans = null, string previousLevel = null, int[] cards = null,
            Action<CampaignState> restoreState = null, string selectedStart = null)
        {
            var preview = new GameObject("HP2 Map Preview").AddComponent<MapPreview>();
            try
            {
                string dataRoot = Directory.GetParent(Path.GetDirectoryName(package.Path)).FullName;
                preview.State = new CampaignState(Path.Combine(dataRoot, "System", "FrontEnd.ini"), initialState);
                preview.State.RestoreInventory(learnedSpells, objective, beans, cards);
                // Direct entry to a challenge starts after the corresponding classroom lesson.
                if (learnedSpells == null) switch (Path.GetFileNameWithoutExtension(package.Path).ToLowerInvariant())
                {
                    case "ch4spongify": preview.State.LearnSpell(21); goto case "ch3diffindo";
                    case "ch3diffindo": preview.State.LearnSpell(19); goto case "ch2skurge";
                    case "ch2skurge": preview.State.LearnSpell(20); goto case "ch1rictusempra";
                    case "ch1rictusempra": preview.State.LearnSpell(22); break;
                }
                restoreState?.Invoke(preview.State);
                preview.playCampaign = playCampaign;
                loadRoutine = preview.LoadRoutine(package, previousLevel, selectedStart: selectedStart);
                return preview;
            }
            catch
            {
                Destroy(preview.gameObject);
                throw;
            }
        }

        internal static void Drive(IEnumerator routine)
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(routine);
            try
            {
                while (stack.Count > 0)
                {
                    var top = stack.Peek();
                    if (!top.MoveNext()) { stack.Pop(); continue; }
                    if (top.Current is IEnumerator nested) stack.Push(nested);
                }
            }
            finally
            {
                while (stack.Count > 0) (stack.Pop() as IDisposable)?.Dispose();
            }
        }

        private void Load(UnrealPackage package, string previousLevel, bool respawning = false, string selectedStart = null) =>
            Drive(LoadRoutine(package, previousLevel, respawning, selectedStart));

        private IEnumerator LoadRoutine(UnrealPackage package, string previousLevel, bool respawning = false, string selectedStart = null)
        {
            var next = new GameObject(Path.GetFileNameWithoutExtension(package.Path));
            next.SetActive(false);
            next.transform.SetParent(transform, false);
            var scene = next.AddComponent<MapSceneContents>();
            bool completed = false;
            var sliceClock = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                string stateAtLoad = State.Current;
                yield return scene.Build(package, stateAtLoad, previousLevel, selectedStart);
                MapLoadingScreen.SetProgress(.68f);
                if (sliceClock.ElapsedMilliseconds >= 18) { yield return null; sliceClock.Restart(); }
                if (playCampaign) MapSavePoints.Install(package, this, scene, scene.Bsp, stateAtLoad);
                MapLoadingScreen.SetProgress(.69f);
                if (sliceClock.ElapsedMilliseconds >= 18) { yield return null; sliceClock.Restart(); }
                var nextCounters = new MapEventCounters(package, stateAtLoad);
                var nextDispatchers = MapDispatchers.Install(package,next.transform,stateAtLoad,SendTrigger);
                var exits = MapTransitions.Read(package, stateAtLoad);
                var touchRelays = MapTransitions.ReadRelays(package, stateAtLoad);
                var nextSpellBookBypasses = MapTransitions.ReadSpellBookBypasses(package, stateAtLoad);
                MapLoadingScreen.SetProgress(.70f);
                if (sliceClock.ElapsedMilliseconds >= 18) { yield return null; sliceClock.Restart(); }
                var snakeTraps = SnakeHeadFireTraps.Install(package, next.transform, scene.Player, stateAtLoad);
                MapLoadingScreen.SetProgress(.71f);
                if (sliceClock.ElapsedMilliseconds >= 18) { yield return null; sliceClock.Restart(); }
                var nextParticles = MapParticleEffects.Install(package, next.transform, State.Current, snakeTraps?.ConsumedMarkers);
                MapLoadingScreen.SetProgress(.73f);
                if (sliceClock.ElapsedMilliseconds >= 18) { yield return null; sliceClock.Restart(); }
                var nextSounds = MapSoundEffects.Install(package, next.transform, State.Current);
                MapLoadingScreen.SetProgress(.75f);
                if (sliceClock.ElapsedMilliseconds >= 18) { yield return null; sliceClock.Restart(); }
                MapSecretMarkers.Install(package, next.transform, stateAtLoad, scene.Player, nextSounds);
                MapDestructionFeedback.Install(package, next.transform, stateAtLoad, nextParticles, nextSounds);
                snakeTraps?.Bind(nextParticles, nextSounds);
                MapLoadingScreen.SetProgress(.77f);
                if (sliceClock.ElapsedMilliseconds >= 18) { yield return null; sliceClock.Restart(); }
                var nextTransformation = HarryTransformation.Install(package, next.transform, State, nextParticles);
                var nextElevators = MapElevators.Install(package, next.transform, stateAtLoad, SendTrigger);
                var nextAttachments = MapMoverAttachments.Prepare(package, next.transform);
                PicturePuzzleTriggers.Install(package,next.transform,stateAtLoad,nextElevators,SendTrigger);
                MapLoadingScreen.SetProgress(.78f);
                if (sliceClock.ElapsedMilliseconds >= 18) { yield return null; sliceClock.Restart(); }
                var nextMusic = MapMusic.Install(package, next.transform, tag => SendTrigger(tag), stateAtLoad);
                MapLoadingScreen.SetProgress(.79f);
                if (sliceClock.ElapsedMilliseconds >= 18) { yield return null; sliceClock.Restart(); }
                if (playCampaign) SleepingGoyle.Install(package, next.transform, stateAtLoad, nextMusic, exit => Request(exit));
                var nextSpells = SpellInteraction.Install(package, next.transform, SendTrigger, SendTriggerWithoutInstigator, State, stateAtLoad);
                MapLoadingScreen.SetProgress(.81f);
                if (sliceClock.ElapsedMilliseconds >= 18) { yield return null; sliceClock.Restart(); }
                DuelEncounter.Install(package, next.transform, State, SendTriggerWithoutInstigator);
                var nextLessons = SpellLesson.Install(package, next.transform, State, stateAtLoad, SendTrigger);
                var nextDirector = CutsceneDirector.Install(package, next.transform, SendTrigger, State);
                MapLoadingScreen.SetProgress(.83f);
                if (sliceClock.ElapsedMilliseconds >= 18) { yield return null; sliceClock.Restart(); }
                VendorInteractions.Install(package, next.transform, State, nextDirector, Request);
                MapLoadingScreen.SetProgress(.84f);
                if (sliceClock.ElapsedMilliseconds >= 18) { yield return null; sliceClock.Restart(); }
                var animalSettings = new MapLightSettings(package);
                PigBehavior.Install(package, next.transform, nextSpells, animalSettings, nextDirector, stateAtLoad);
                HedwigBehavior.Install(package, next.transform, animalSettings, nextDirector, stateAtLoad);
                GhostBehavior.Install(package, next.transform, animalSettings, nextDirector, stateAtLoad);
                MapLoadingScreen.SetProgress(.85f);
                if (sliceClock.ElapsedMilliseconds >= 18) { yield return null; sliceClock.Restart(); }
                FawkesAudio.Install(package, next.transform, animalSettings, stateAtLoad);
                MixingCauldrons.Install(package, next.transform, State, SendTrigger);
                MapLoadingScreen.SetProgress(.86f);
                if (sliceClock.ElapsedMilliseconds >= 18) { yield return null; sliceClock.Restart(); }
                ChallengeStarPickups.Install(package, next.transform, stateAtLoad, nextDirector, SendTrigger);
                nextAttachments.Complete();
                MapLoadingScreen.SetProgress(.88f);
                if (sliceClock.ElapsedMilliseconds >= 18) { yield return null; sliceClock.Restart(); }
                if (current)
                {
                    Hp2.Player.CampaignSaves.FinishEntry(this);
                    current.gameObject.SetActive(false);
                    Destroy(current.gameObject);
                }
                current = scene;
                MapLoadingScreen.SetProgress(.92f);
                director = nextDirector;
                spells = nextSpells;
                lessons = nextLessons;
                music = nextMusic;
                counters = nextCounters;
                mapDispatchers = nextDispatchers;
                elevators = nextElevators;
                soundEffects = nextSounds;
                particleEffects = nextParticles;
                transformation = nextTransformation;
                transitions = exits;
                relays = touchRelays;
                spellBookBypasses = nextSpellBookBypasses;
                State.SpellBookCheckBypassed = false;
                patrolTriggers = MapPatrolTriggers.Install(package,next.transform,stateAtLoad,SendTrigger);
                boulderChase = MapBoulderChase.Install(package,next.transform,stateAtLoad);
                moverTouches = new MapMoverTouches(package,next.transform,relays);
                if (elevators) elevators.BindMoverContacts(package,next.transform);
                MapLoadingScreen.SetProgress(.95f);
                creatureContacts.Clear();
                var targets = next.GetComponentsInChildren<PlacedSpellTargets>(true);
                foreach (var relay in relays)
                    foreach (var target in targets)
                        if (target.Triggers(relay.TouchVolume))
                        {
                            if (!creatureContacts.TryGetValue(relay,out var contacts))
                                creatureContacts[relay] = contacts = new List<CreatureContact>();
                            contacts.Add(new CreatureContact { Actor = target });
                        }
                activeRelays.Clear();
                nextTouch.Clear();
                nextRepeat.Clear();
                foreach (var relay in relays)
                    if (relay.InitiallyActive) activeRelays.Add(relay);
                consumed.Clear();
                overlapping.Clear();
                MapPath = package.Path;
                string mapName = Path.GetFileNameWithoutExtension(MapPath);
                startsWithTitles = playCampaign && mapName.Equals("PrivetDr", StringComparison.OrdinalIgnoreCase) &&
                    stateAtLoad.Equals("GState000", StringComparison.OrdinalIgnoreCase);
                startsWithShotCamera = playCampaign &&
                    (mapName.Equals("PrivetDr", StringComparison.OrdinalIgnoreCase) ||
                     mapName.Equals("FlyingFordCutScene", StringComparison.OrdinalIgnoreCase));
                StateAtLoad = stateAtLoad;
                PreviousLevelAtLoad = previousLevel;
                SelectedStartAtLoad = selectedStart;
                var info = Array.Find(package.Exports, e => package.ClassName(e) == "LevelInfo");
                string entry = info == null ? null : ActorProperties.Read(package, info).LevelEnterText;
                if (string.IsNullOrEmpty(entry)) entry = Path.GetFileName(package.Path);
                int extension = entry.IndexOf('.');
                levelTravelName = extension < 0 ? entry : entry.Substring(0, extension);
                next.SetActive(true);
                TrackArrivalExit();
                scene.CaptureSky();
                if (playCampaign) director.ScheduleLevelStart(Time.timeAsDouble);
                Physics.SyncTransforms();
                if (!respawning)
                {
                    Hp2.Player.CampaignSaves.Entered(this);
                MapEntered?.Invoke(this);
                }
                MapLoadingScreen.SetProgress(1f);
                completed = true;
            }
            finally
            {
                if (!completed)
                {
                    scene.ReleaseResources();
                    Destroy(next);
                }
            }
        }

        public bool SendTrigger(string tag) => Dispatch(tag, null);

        private bool SendTriggerWithoutInstigator(string tag) => Dispatch(tag, null, hasInstigator: false);

        internal Hp2.Player.MapBookSnapshot CaptureWorld() =>
            Hp2.Player.MapBookSnapshot.Take(this, current.transform, current.Player);

        internal void SaveBook() => SaveAtBook(0);

        internal void SaveAtBook(int minimumSavedHealth)
        {
            spells?.ClearDestroyedPadlockAimsForSave();
            Hp2.Player.CampaignSaves.Book(this, CaptureWorld(), minimumSavedHealth);
        }

        internal Camera CheckpointCamera(bool entering)
        {
            if (!current) return null;
            if (entering && startsWithShotCamera)
            {
                var shot = director.CheckpointShot;
                // The authored opening points at a title card before tilting down to the street.
                if (startsWithTitles && shot && shot.transform.forward.y > -.4f) return null;
                return shot;
            }
            return PickupHudOverlay.FindView(current.transform);
        }

        private void OnApplicationQuit() => Hp2.Player.CampaignSaves.FinishEntry(this);

        internal void ReloadBook(UnrealPackage map, string previous, CampaignState state, string currentState,
            Hp2.Player.MapBookSnapshot world, string selectedStart = null)
        {
            pending = null;
            var oldState = State;
            State = state;
            try { Load(map, previous, true, selectedStart); }
            catch { State = oldState; throw; }
            RestoreBook(currentState, world);
        }

        internal void RestoreBook(string currentState, Hp2.Player.MapBookSnapshot world)
        {
            if (!string.IsNullOrEmpty(currentState) && currentState != State.Current)
                State.TryExecute("Harry ChangeGameState " + currentState, awardGStateRewards: false);
            if (world != null)
            {
                world.Apply(this, current.transform, current.Player);
                TrackArrivalExit();
            }
        }

        [Serializable] private sealed class TouchState
        {
            public string name;
            public List<string> movers;
            public bool active, used, inside;
            public float delay, repeat;
        }
        [Serializable] private sealed class SavedWorld
        {
            public List<TouchState> triggers = new List<TouchState>();
            public string counters, blockers;
            public bool spellBookCheckBypassed;
        }
        public string CaptureCheckpoint()
        {
            var saved = new SavedWorld
            {
                counters = counters.Capture(), blockers = current.Blockers.Capture(),
                spellBookCheckBypassed = State.SpellBookCheckBypassed
            };
            foreach (var r in relays) saved.triggers.Add(new TouchState {name = r.Name, active = activeRelays.Contains(r),
                movers = moverTouches.Capture(r), used = consumed.Contains(r), inside = overlapping.Contains(r), delay = nextTouch.TryGetValue(r,out float t) ? Mathf.Max(0,t-Time.time) : -1,
                repeat = nextRepeat.TryGetValue(r,out float s) ? Mathf.Max(0,s-Time.time) : -1});
            return JsonUtility.ToJson(saved);
        }
        public void RestoreCheckpoint(string data)
        {
            var saved = JsonUtility.FromJson<SavedWorld>(data);
            counters.Restore(saved.counters);
            current.Blockers.Restore(saved.blockers);
            State.SpellBookCheckBypassed = spellBookBypasses.Count != 0 && saved.spellBookCheckBypassed;
            var snakeTraps = current.GetComponent<SnakeHeadFireTraps>();
            var completedTrapEvents = snakeTraps ? new List<string>() : null;
            foreach (var row in saved.triggers)
            {
                var relay = relays.Find(r => r.Name == row.name);
                if (relay == null) continue;
                if (row.active) activeRelays.Add(relay); else activeRelays.Remove(relay);
                moverTouches.Restore(relay,row.movers);
                if (row.used)
                {
                    consumed.Add(relay);
                    completedTrapEvents?.Add(relay.Event);
                }
                if (row.inside) overlapping.Add(relay);
                if (row.delay >= 0) nextTouch[relay] = Time.time + row.delay;
                if (row.repeat >= 0) nextRepeat[relay] = Time.time + row.repeat;
            }
            snakeTraps?.RestoreTriggerHistory(completedTrapEvents);
        }

        internal bool HasConsumedTriggerEvent(string tag)
        {
            foreach (var relay in consumed)
                if (string.Equals(relay.Event, tag, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private bool Dispatch(string tag, MapTransitionRelay sender, string touchSource = null, bool hasInstigator = true)
        {
            if (string.IsNullOrWhiteSpace(tag) || string.Equals(tag, "None", StringComparison.OrdinalIgnoreCase))
                return false;
            if (!dispatching.Add(tag)) return false;
            try
            {
                bool handled = director && director.SendTrigger(tag);
                if (current)
                {
                    foreach (var pot in current.GetComponentsInChildren<MixingCauldrons>()) handled |= pot.Receive(tag);
                    if (current.TryGetComponent<SnakeHeadFireTraps>(out var snakeTraps))
                        handled |= snakeTraps.Receive(tag);
                    handled |= current.StartDuelCamera(tag);
                    if (current.Peeves) handled |= current.Peeves.Trigger(tag);
                    foreach (var ecto in current.GetComponentsInChildren<EctoplasmTargets>()) handled |= ecto.Trigger(tag);
                    handled |= current.TriggerMovers(tag, touchSource);
                    if (current.TryGetComponent<MapTriggerLights>(out var triggerLights)) handled |= triggerLights.Receive(tag);
                    if (current.TryGetComponent<MapSecretMarkers>(out var secretMarkers))
                        handled |= secretMarkers.Receive(tag);
                    if (current.TryGetComponent<MapDestructionFeedback>(out var destruction))
                        handled |= destruction.Receive(tag);
                    handled |= current.Blockers.Trigger(tag);
                    foreach (var tree in current.GetComponentsInChildren<Hp2.Models.WillowTree>())
                        handled |= tree.ReceiveTrigger(tag);
                }
                if (mapDispatchers) handled |= mapDispatchers.Receive(tag);
                if (elevators) handled |= elevators.Receive(tag);
                if (patrolTriggers) handled |= patrolTriggers.Receive(tag);
                if (current && current.TryGetComponent<Hp2.Models.AmbientCreatureGenerators>(out var generators))
                    handled |= generators.Receive(tag);
                if (boulderChase) handled |= boulderChase.Receive(tag);
                if (counters != null)
                    handled |= counters.Receive(tag, hasInstigator ? SendTrigger : SendTriggerWithoutInstigator,
                        hasInstigator ? director.ShowMessage : null);
                if (spells) handled |= spells.ReceiveTrigger(tag);
                if (current && current.TryGetComponent<TriggeredItemSpawns>(out var itemSpawns))
                    handled |= itemSpawns.Receive(tag);
                if (lessons) handled |= lessons.ReceiveTrigger(tag);
                if (particleEffects) handled |= particleEffects.SendTrigger(tag);
                if (transformation) handled |= transformation.Receive(tag);
                if (soundEffects) handled |= soundEffects.SendTrigger(tag);
                if (music) handled |= music.SendTrigger(tag);
                foreach (var relay in relays)
                {
                    if (!string.Equals(tag, relay.Tag, StringComparison.OrdinalIgnoreCase)) continue;
                    bool active = activeRelays.Contains(relay);
                    bool recheckContacts = false;
                    switch ((relay.InitialState ?? "").ToLowerInvariant())
                    {
                        case "othertriggertoggles":
                            active = !active;
                            recheckContacts = active;
                            break;
                        case "othertriggerturnson":
                            recheckContacts = !active;
                            active = true;
                            break;
                        case "othertriggerturnsoff":
                            active = false;
                            break;
                        case "othertriggerdetermines":
                            if (sender != null && sender.TellOtherTrigger <= 1)
                            {
                                active = sender.TellOtherTrigger == 0;
                                recheckContacts = active;
                            }
                            break;
                    }
                    if (active)
                    {
                        if (activeRelays.Add(relay)) overlapping.Remove(relay);
                        // The original Trigger runs Touch before its global event handler.
                        if (recheckContacts && current) CheckRelayTouch(relay, recheck: true);
                        if (activeRelays.Contains(relay))
                        {
                            if (relay.DoActionWhenTriggered) FireRelay(relay);
                            else if (relay.SendEventOnEvent) Dispatch(relay.Event, relay);
                        }
                    }
                    else
                    {
                        activeRelays.Remove(relay);
                        nextRepeat.Remove(relay);
                    }
                    handled = true;
                }
                foreach (var bypass in spellBookBypasses)
                    if (string.Equals(tag, bypass.Tag, StringComparison.OrdinalIgnoreCase))
                    {
                        EnableSpellBookBypass(bypass.Tag);
                        handled = true;
                    }
                return RouteExit(tag) || handled;
            }
            finally { dispatching.Remove(tag); }
        }

        private bool RouteExit(string tag)
        {
            MapTransition match = null;
            foreach (var exit in transitions)
            {
                if (!string.Equals(tag, exit.Tag, StringComparison.OrdinalIgnoreCase)) continue;
                if (match != null)
                {
                    Debug.LogWarning($"Travel event {tag} has multiple destination actors in {MapPath}.", this);
                    return false;
                }
                match = exit;
            }
            return match != null && Request(match);
        }

        private bool Request(MapTransition exit)
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--verify-embedded-only") >= 0)
            {
                Debug.Log($"Embedded test travel request {exit.Name} to {exit.Destination}");
                return true;
            }
            if (MapLoadingScreen.Active || Hp2.Player.CampaignSaveNotice.Active ||
                Hp2.Spells.WizardCardPickups.Celebrating) return false;
            if (pending != null) return pending == exit;
            pending = exit;
            return true;
        }

        private void LateUpdate()
        {
            if (!current || Hp2.Player.CampaignPauseMenu.DebugOpen || MapLoadingScreen.Active ||
                Hp2.Player.CampaignSaveNotice.Active || Hp2.Spells.WizardCardPickups.Celebrating) return;
            if (pending == null) CheckTouch();
            if (pending == null)
            {
#if !UNITY_WEBGL
                WarmNearestExit();
#endif
                return;
            }
            var exit = pending;
            pending = null;
            StartCoroutine(TravelAfterLoadingScreen(exit));
        }

#if !UNITY_WEBGL
        System.Threading.Tasks.Task<bool> warming;
        float nextWarm;
        string warmedFrom, warmedTo;

        static UnrealPackage PrepareMap(string path)
        {
            var package=UnrealPackage.Open(path);
            Hp2.Geometry.BspWorld.Prepare(package);
            return package;
        }

        void WarmNearestExit()
        {
            if (Time.unscaledTime<nextWarm || !current.Player || transitions==null ||
                (warming!=null && !warming.IsCompleted)) return;
            nextWarm=Time.unscaledTime+.25f;
            var position=current.Player.transform.position;
            MapTransition nearest=null;
            float best=9f*9f;
            foreach(var gate in transitions)
            {
                if(string.IsNullOrEmpty(gate.Destination)) continue;
                float d=(gate.Position-position).sqrMagnitude;
                if(d>=best) continue;
                best=d;
                nearest=gate;
            }
            if(nearest==null || (warmedFrom==MapPath && warmedTo==nearest.Destination)) return;
            warmedFrom=MapPath;
            warmedTo=nearest.Destination;
            var directory=Path.GetDirectoryName(MapPath);
            string destination=warmedTo;
            warming=System.Threading.Tasks.Task.Run(() =>
            {
                // Speculation never commits state. Travel validates again.
                try { PrepareMap(ResolveMap(directory,destination)); return true; }
                catch (Exception) { return false; }
            });
        }
#endif

        private IEnumerator TravelAfterLoadingScreen(MapTransition exit)
        {
            var job = MapLoadingScreen.Track(TravelWork(exit));
            yield return MapLoadingScreen.Run(job);
            if (job.Error == null) yield break;
            exit.OnLoadFailed?.Invoke();
            Debug.LogError($"Travel via {exit.Name} to {exit.Destination} failed: {job.Error.Message}", this);
        }

        private IEnumerator TravelWork(MapTransition exit)
        {
            string path = ResolveMap(Path.GetDirectoryName(MapPath), exit.Destination);
            // The opaque loading screen is drawn by OnGUI. Suspend only existing
            // game views; video, UI and the new scene's cameras keep their own state.
            var suspended = new List<Camera>();
            try
            {
                if (MapLoadingScreen.Active)
                    foreach (var camera in Camera.allCameras)
                        if (camera && camera.enabled && !camera.targetTexture &&
                            camera.GetComponent<Hp2.Rendering.Hp2PostEffect>())
                        {
                            suspended.Add(camera);
                            camera.enabled = false;
                        }
#if !UNITY_WEBGL
                if (warming!=null && warmedFrom==MapPath && warmedTo==exit.Destination)
                {
                    while (!warming.IsCompleted) yield return null;
                    if (warming.Result) Debug.Log($"Travel prepared nearby map {exit.Destination}");
                }
                var prepare=System.Threading.Tasks.Task.Run(() => PrepareMap(path));
                while (!prepare.IsCompleted) yield return null;
                var package=prepare.GetAwaiter().GetResult();
#else
                var package=UnrealPackage.Open(path);
#endif
                yield return LoadRoutine(package, levelTravelName);
            }
            finally
            {
                foreach (var camera in suspended)
                    if (camera) camera.enabled = true;
            }
        }

        private static string ResolveMap(string directory, string name)
        {
            if (string.IsNullOrWhiteSpace(name) || name != Path.GetFileName(name))
                throw new InvalidDataException("Invalid map destination " + name);
            foreach (string candidate in Directory.EnumerateFiles(directory, "*.unr"))
            {
                if (string.Equals(Path.GetFileNameWithoutExtension(candidate),
                    Path.GetFileNameWithoutExtension(name), StringComparison.OrdinalIgnoreCase)) return candidate;
            }
            throw new FileNotFoundException("Map not found", name);
        }

        private void TrackArrivalExit()
        {
            if (string.IsNullOrEmpty(PreviousLevelAtLoad)) return;
            string origin = Path.GetFileNameWithoutExtension(PreviousLevelAtLoad);
            foreach (var exit in transitions)
            {
                if (exit.DirectTouch && string.Equals(Path.GetFileNameWithoutExtension(exit.Destination), origin,
                    StringComparison.OrdinalIgnoreCase))
                {
                    // An arrival inside the return portal is ongoing contact. Leaving it rearms the exit.
                    Entered(exit, exit.TouchVolume);
                }
            }
        }

        private void EnableSpellBookBypass(string tag)
        {
            // TriggerTurnOnAllSpells changes the current Harry for this level only.
            const string message = "<*> Turning on ALL spells for this level!! <*>";
            if (director) director.ShowMessage(message);
            Debug.Log($"ClientMessage {tag}: {message}");
            State.SpellBookCheckBypassed = true;
        }

        private void CheckTouch()
        {
            var player = current.Player;
            bool playerCollides = player && player.enabled && player.gameObject.activeInHierarchy;
            foreach (var bypass in spellBookBypasses)
            {
                if (!playerCollides || !bypass.CollideActors) overlapping.Remove(bypass);
                else if (Entered(bypass, bypass)) EnableSpellBookBypass(bypass.Tag);
            }

            foreach (var exit in transitions)
            {
                if (exit.DirectTouch && Entered(exit, exit.TouchVolume))
                {
                    Request(exit);
                    return;
                }
            }
            foreach (var relay in relays)
            {
                CheckRelayTouch(relay);
                if (pending != null) return;
            }
        }

        private void CheckRelayTouch(MapTransitionRelay relay, bool recheck = false)
        {
            if (!activeRelays.Contains(relay) || consumed.Contains(relay)) return;
            bool entered = false;
            if (relay.DirectTouch)
            {
                var player = current.Player;
                if (recheck && (!player || !player.enabled || !player.gameObject.activeInHierarchy))
                    overlapping.Remove(relay);
                else entered = Entered(relay, relay.TouchVolume);
            }
            bool touching = overlapping.Contains(relay);
            if (creatureContacts.TryGetValue(relay, out var contacts))
                foreach (var contact in contacts)
                {
                    bool inside = contact.Actor && contact.Actor.Inside(relay.TouchVolume);
                    if (inside && !contact.Inside)
                    {
                        entered = true;
                        Debug.Log($"Creature {contact.Actor.name} entered {relay.Name} ({relay.Event})");
                    }
                    contact.Inside = inside;
                    touching |= inside;
                }
            moverTouches.Check(relay, ref entered, ref touching);
            if (!touching)
            {
                if (!recheck)
                {
                    current.ReleaseMovers(relay.Event, relay.Name);
                    nextRepeat.Remove(relay);
                }
                return;
            }
            bool repeating = nextRepeat.TryGetValue(relay, out float due) && Time.time >= due;
            if (!recheck && !entered && !repeating) return;
            if (nextTouch.TryGetValue(relay, out float next) && Time.time < next) return;
            FireRelay(relay, true);
        }

        private void FireRelay(MapTransitionRelay relay, bool touched = false)
        {
            if (relay.OnceOnly) consumed.Add(relay);
            else if (relay.RepeatTriggerTime > 0f) nextRepeat[relay] = Time.time + relay.RepeatTriggerTime;
            if (relay.ReTriggerDelay > 0f) nextTouch[relay] = Time.time + relay.ReTriggerDelay;
            Dispatch(relay.Event, relay, touched && !relay.OnceOnly ? relay.Name : null);
        }

        private bool Entered(object actor, ActorProperties volume)
        {
            var player = current.Player;
            bool inside = TriggerVolume.Overlaps(volume, player.transform.TransformPoint(player.center), player.radius, player.height * .5f);
            if (inside) return overlapping.Add(actor);
            overlapping.Remove(actor);
            return false;
        }
    }
}
