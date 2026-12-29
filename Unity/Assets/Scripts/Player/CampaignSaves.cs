using System;
using System.Collections;
using System.Globalization;
using System.IO;
using Hp2.Cutscenes;
using Hp2.Packages;
using Hp2.Preview;
using UnityEngine;

namespace Hp2.Player
{
    public static class CampaignSaves
    {
        [Serializable]
        private sealed class Checkpoint
        {
            public string mapPath;
            public string state;
            public string savedUtc, previewJpeg;
            public string previousLevel, currentState, selectedStart;
            public MapBookSnapshot world;
            public byte[] spells;
            public string objective;
            public int health, quidditchMatchIndex;
            public CampaignState.QuidditchResult[] quidditchResults;
            public string playerMesh;
            public string[] pickedBeans;
            public CampaignState.VendorSave vendors;
            public int[] wizardCards;
            public string[] ingredientPickups, healthPickups;
            public int boomslangSkins, bicornHorns, wiggenBark, flobberMucus, wiggenwellPotions;
            public int[] housePoints;
            public Hp2.Cutscenes.CampaignState.ChallengeRecord[] challenges;
            public CampaignState.CandySource[] candies;
            public int knightAttempts;
        }

        private static string SlotPath(int slot)
        {
            if (slot < 1 || slot > 6) throw new ArgumentOutOfRangeException(nameof(slot));
            string profile = Environment.GetEnvironmentVariable("HP2_CAMPAIGN_SAVE_DIR");
            if (string.IsNullOrWhiteSpace(profile)) profile = Application.persistentDataPath;
            return Path.Combine(Path.GetFullPath(profile), $"campaign-slot-{slot}.json");
        }
        internal sealed class SlotInfo
        {
            internal int Number;
            internal string MapName;
            internal string MapState;
            internal bool Available;
            internal DateTimeOffset? SavedUtc;
            internal Texture2D Preview;
            internal string LocalTime => SavedUtc?.ToLocalTime().ToString("dd.MM.yyyy, HH:mm",
                CultureInfo.InvariantCulture) ?? "Дата неизвестна";
        }

        internal static SlotInfo ReadSlot(int slot)
        {
            string path = SlotPath(slot);
            Checkpoint saved = null;
            try { saved = Read(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (ArgumentException) { }
            if (saved == null && !File.Exists(path)) return null;

            DateTimeOffset? timestamp = null;
            if (DateTimeOffset.TryParseExact(saved?.savedUtc, "O", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var utc))
                timestamp = utc.ToUniversalTime();
            else
            {
                try
                {
                    DateTime modified = File.GetLastWriteTimeUtc(path);
                    if (modified > DateTime.FromFileTimeUtc(0)) timestamp = new DateTimeOffset(modified);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return new SlotInfo
            {
                Number = slot,
                MapName = Path.GetFileNameWithoutExtension(saved?.mapPath),
                MapState = saved?.state,
                Available = File.Exists(saved?.mapPath),
                SavedUtc = timestamp,
                Preview = ReadPreview(saved?.previewJpeg)
            };
        }

        private static Texture2D ReadPreview(string jpeg)
        {
            if (string.IsNullOrEmpty(jpeg) || jpeg.Length > 256 * 1024) return null;
            Texture2D texture = null;
            try
            {
                var bytes = Convert.FromBase64String(jpeg);
                texture = new Texture2D(2, 2, TextureFormat.RGB24, false);
                if (texture.LoadImage(bytes, true)) return texture;
                UnityEngine.Object.Destroy(texture);
            }
            catch (FormatException) { }
            catch (UnityException) { UnityEngine.Object.Destroy(texture); }
            return null;
        }

        private static Checkpoint Read(string path)
        {
            var saved = JsonUtility.FromJson<Checkpoint>(File.ReadAllText(path));
            if (saved == null || string.IsNullOrEmpty(saved.mapPath) || string.IsNullOrEmpty(saved.state))
                throw new InvalidDataException("Invalid campaign save.");
            return saved;
        }

        private sealed class Session
        {
            internal string Path;
            internal bool DebugCopy;
            internal Checkpoint Entry;
            internal Checkpoint Last;
            internal Checkpoint PendingEntry;
        }

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<MapPreview,Session> Sessions =
            new System.Runtime.CompilerServices.ConditionalWeakTable<MapPreview,Session>();

        internal static void Entered(MapPreview map)
        {
            var session = Sessions.GetOrCreateValue(map);
            session.Last = session.Entry = Capture(map, null);
            if (session.Path == null) return;
            session.PendingEntry = session.Last;
            map.StartCoroutine(WriteEntry(map, session, session.Last));
        }

        private static IEnumerator WriteEntry(MapPreview map, Session session, Checkpoint checkpoint)
        {
            var endOfFrame = new WaitForEndOfFrame();
            float deadline = Time.realtimeSinceStartup + map.CheckpointCameraTimeout;
            while (session.PendingEntry == checkpoint)
            {
                yield return endOfFrame;
                if (session.PendingEntry != checkpoint) yield break;
                var camera = map.CheckpointCamera(true);
                if (!camera && Time.realtimeSinceStartup < deadline) continue;
                session.PendingEntry = null;
                Write(checkpoint, session.Path, camera);
            }
        }

        internal static void FinishEntry(MapPreview map)
        {
            if (!Sessions.TryGetValue(map, out var session) || session.PendingEntry == null) return;
            var checkpoint = session.PendingEntry;
            session.PendingEntry = null;
            Write(checkpoint, session.Path, map.CheckpointCamera(true));
        }

        public static void Begin(MapPreview map, int slot)
        {
            var session = Sessions.GetOrCreateValue(map);
            session.Path = SlotPath(slot);
            Entered(map);
        }

        internal static void Book(MapPreview map, MapBookSnapshot world, int minimumSavedHealth)
        {
            var session = Sessions.GetOrCreateValue(map);
            session.PendingEntry = null;
            session.Last = Capture(map, world);
            session.Last.health = Math.Max(session.Last.health, minimumSavedHealth);
            if (session.Path != null) Write(session.Last, session.Path, map.CheckpointCamera(false));
        }

        public static MapPreview Load(int slot)
        {
            string path = SlotPath(slot);
            var saved = Read(path);
            var map = MapPreview.Open(UnrealPackage.Open(saved.mapPath), true, saved.state, saved.spells, saved.objective,
                saved.pickedBeans, saved.previousLevel, saved.wizardCards, state => RestoreStats(state, saved),
                saved.selectedStart);
            map.RestoreBook(saved.currentState, saved.world);
            var session = Sessions.GetOrCreateValue(map);
            session.Last = saved;
            session.Entry = saved;
            session.Path = path;
            return map;
        }

        internal static IEnumerator LoadWork(int slot, Action<MapPreview> loaded)
        {
            string path = SlotPath(slot);
            var saved = Read(path);
            MapPreview map = null;
            bool success = false;
            try
            {
                map = MapPreview.PrepareOpen(UnrealPackage.Open(saved.mapPath), out var load, true, saved.state,
                    saved.spells, saved.objective, saved.pickedBeans, saved.previousLevel, saved.wizardCards,
                    state => RestoreStats(state, saved), saved.selectedStart);
                yield return load;
                map.RestoreBook(saved.currentState, saved.world);
                var session = Sessions.GetOrCreateValue(map);
                session.Last = saved;
                session.Entry = saved;
                session.Path = path;
                loaded(map);
                success = true;
            }
            finally
            {
                if (!success && map) UnityEngine.Object.Destroy(map.gameObject);
            }
        }

        internal static bool Respawn(MapPreview map, int minimumHealth = 0)
        {
            if (!Sessions.TryGetValue(map, out var session) || session.Last == null) return false;
            FinishEntry(map);
            Restore(map, session.Last, restoreWorld: true);
            map.State.Health = Math.Max(map.State.Health, minimumHealth);
            return true;
        }

        internal static bool DebugRestart(MapPreview map)
        {
            if (!Sessions.TryGetValue(map, out var session) || session.Entry == null) return false;
            Restore(map, session.Entry, restoreWorld: false);
            Entered(map);
            return true;
        }

        internal static bool HasDebugCheckpoint(MapPreview map) =>
            Sessions.TryGetValue(map, out var session) && session.Last != null;

        internal static bool HasOriginalSlot(MapPreview map) =>
            Sessions.TryGetValue(map, out var session) && session.Path != null && !session.DebugCopy;

        internal static bool HasDebugCopy(MapPreview map) =>
            Sessions.TryGetValue(map, out var session) && session.DebugCopy;

        internal static void UseDebugCopy(MapPreview map)
        {
            if (!HasOriginalSlot(map)) return;
            var session = Sessions.GetOrCreateValue(map);
            string slot = Path.GetFileNameWithoutExtension(session.Path);
            string copy = Path.Combine(Path.GetDirectoryName(session.Path), "Debug", slot + "-" + Guid.NewGuid().ToString("N") + ".json");
            if (!Write(session.Last, copy, null))
                throw new IOException("Не удалось создать отладочную копию сохранения.");
            session.Path = copy;
            session.DebugCopy = true;
            session.PendingEntry = null;
            Debug.Log("Campaign debug save " + session.Path);
        }

        private static void Restore(MapPreview map, Checkpoint saved, bool restoreWorld)
        {
            var root = Directory.GetParent(Path.GetDirectoryName(saved.mapPath)).FullName;
            var state = new Hp2.Cutscenes.CampaignState(Path.Combine(root, "System", "FrontEnd.ini"), saved.state);
            state.RestoreInventory(saved.spells, saved.objective, saved.pickedBeans, saved.wizardCards);
            RestoreStats(state, saved);
            state.CarryDebugOverridesFrom(map.State);
            map.ReloadBook(UnrealPackage.Open(saved.mapPath), saved.previousLevel, state,
                restoreWorld ? saved.currentState : null, restoreWorld ? saved.world : null, saved.selectedStart);
        }

        private static void RestoreStats(Hp2.Cutscenes.CampaignState state, Checkpoint c)
        {
            state.QuidditchMatchIndex = c.quidditchMatchIndex;
            state.RestoreQuidditch(c.quidditchResults);
            if (c.health > 0) state.Health = c.health;
            state.RestoreHealthPickups(c.healthPickups);
            state.IsGoyle = c.playerMesh == null
                ? string.Equals(c.currentState ?? c.state, "GState120", StringComparison.OrdinalIgnoreCase)
                : string.Equals(c.playerMesh, "skGoyleMesh", StringComparison.OrdinalIgnoreCase);
            state.RestorePotions(c.ingredientPickups, c.wiggenBark, c.flobberMucus, c.wiggenwellPotions, c.bicornHorns, c.boomslangSkins);
            state.RestoreVendors(c.vendors);
            state.RestoreChallenges(c.challenges);
            state.RestoreHousePoints(c.housePoints);
            state.RestoreCandies(c.candies);
            state.RestoreKnightAttempts(c.knightAttempts);
        }

        private static Checkpoint Capture(MapPreview map, MapBookSnapshot world) =>
            new Checkpoint { mapPath = map.MapPath, state = map.StateAtLoad, currentState = map.State.Current,
                world = world, playerMesh = map.State.IsGoyle ? "skGoyleMesh" : "skharryMesh", health = map.State.Health, quidditchMatchIndex = map.State.QuidditchMatchIndex, quidditchResults = map.State.QuidditchResults, spells = map.State.LearnedSpells, objective = map.State.ObjectiveId, pickedBeans = map.State.PickedBeans,
                boomslangSkins = map.State.BoomslangSkins, bicornHorns = map.State.BicornHorns, ingredientPickups = map.State.IngredientPickups, healthPickups = map.State.HealthPickups, wiggenBark = map.State.WiggenBark, flobberMucus = map.State.FlobberMucus,
                wiggenwellPotions = map.State.WiggenwellPotions, challenges = map.State.ChallengeRecords,
                wizardCards = map.State.CaptureWizardCardOrder(), housePoints = map.State.HousePoints,
                previousLevel = map.PreviousLevelAtLoad, selectedStart = map.SelectedStartAtLoad, vendors = map.State.CaptureVendors(),
                candies = map.State.CaptureCandies(), knightAttempts = map.State.KnightAttempts };

        private static bool Write(Checkpoint checkpoint, string path, Camera camera)
        {
            if (camera)
            {
                try { checkpoint.previewJpeg = Convert.ToBase64String(CampaignPlayer.RenderCameraFrame(camera, 320, 180, true)); }
                catch (Exception error) { Debug.LogWarning("Кадр сохранения: " + error.Message); }
            }
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                checkpoint.savedUtc = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);
                File.WriteAllText(temp, JsonUtility.ToJson(checkpoint));
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
                Debug.Log("Campaign checkpoint " + Path.GetFileName(checkpoint.mapPath) + " " + checkpoint.currentState);
                return true;
            }
            catch (IOException error) { Debug.LogWarning("Ошибка сохранения кампании: " + error.Message); }
            catch (UnauthorizedAccessException error) { Debug.LogWarning("Ошибка сохранения кампании: " + error.Message); }
            finally
            {
                try { File.Delete(temp); }
                catch (IOException error) { Debug.LogWarning(error.Message); }
                catch (UnauthorizedAccessException error) { Debug.LogWarning(error.Message); }
            }
            return false;
        }
    }
}
