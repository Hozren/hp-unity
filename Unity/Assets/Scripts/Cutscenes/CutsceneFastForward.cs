using System.Collections.Generic;
using System.IO;
using Hp2.Dialogue;
using Hp2.Models;
using Hp2.Music;
using UnityEngine;

namespace Hp2.Cutscenes
{
    public sealed partial class CutsceneDirector
    {
        private readonly List<Instance> skippedScenes = new List<Instance>();
        private readonly Dictionary<Track, int> skipLines = new Dictionary<Track, int>();
        private readonly HashSet<CharacterModel> skipModels = new HashSet<CharacterModel>();
        private double clockOffset, lastProgress;
        private float savedVolume;
        private bool skipDisplay;
        private string skipCaption;
        private GUIStyle skipStyle;

        public bool StartFastForward()
        {
            if (skipDisplay) return false;
            foreach (var scene in running)
            {
                if (scene.Owner.Properties == null || !scene.Owner.Properties.CutSkipAllowed) continue;
                skippedScenes.Add(scene);
                foreach (var track in scene.Tracks) track.Thread.SetFastForward(true);
            }
            if (skippedScenes.Count == 0) return false;
            if (skipCaption == null)
            {
                string path = Path.Combine(dataRoot, "System", "HPMenu.rus");
                skipCaption = File.Exists(path) && DialogueTable.Load(path).TryGet("SkipCS_0001", out var line)
                    ? line.Text : "";
            }
            savedVolume = AudioListener.volume;
            MapSoundEffects.SetListenerVolume(0f);
            skipDisplay = true;
            lastProgress = Time.realtimeSinceStartupAsDouble;
            Debug.Log("Fast-forward started: " + Path.GetFileName(skippedScenes[0].Owner.Script));
            return true;
        }

        private double UpdateFastForward(double now)
        {
            if (Hp2.Player.CampaignPauseMenu.BlocksGameplayInput) return now + clockOffset;
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) StartFastForward();
            if (!skipDisplay) return now + clockOffset;
            skippedScenes.RemoveAll(scene => scene.Owner.Running != scene);
            if (skippedScenes.Count == 0)
            {
                EndFastForward();
                return now + clockOffset;
            }

            bool advanced = false;
            skipModels.Clear();
            foreach (var scene in skippedScenes)
            {
                foreach (var pending in scene.PendingCues)
                    if (pending.Key && pending.Key.isPlaying) pending.Key.Stop();
                foreach (var track in scene.Tracks)
                {
                    int line = track.Thread.Finished ? -1 : track.Thread.Line;
                    if (!skipLines.TryGetValue(track, out int previous) || previous != line)
                    {
                        skipLines[track] = line;
                        advanced = true;
                    }
                    if (track.Speech && track.Speech.isPlaying) track.Speech.Stop();
                }
                if (!characters) continue;
                if (scene.HoldsPlayer && characters.Player) skipModels.Add(characters.Player);
                foreach (var claim in capturedActors)
                    if (scene.Tracks.Contains(claim.Value) && characters.TryFind(claim.Key, out var model))
                        skipModels.Add(model);
            }

            if (advanced) lastProgress = Time.realtimeSinceStartupAsDouble;
            else if (Time.realtimeSinceStartupAsDouble - lastProgress >= 1.6 && skippedScenes.Count == running.Count)
            {
                // A stalled unsupported command must retain its story work and release the black screen.
                Debug.LogWarning("Fast-forward stalled; restoring normal playback for " + skippedScenes[0].Owner.Script);
                EndFastForward();
                return now + clockOffset;
            }

            // The dispatcher advances real motions and fires their own completion callbacks.
            // If an unskipped instance shares the camera or walking clock, keep that clock at normal speed.
            const float motionStep = 1f;
            if (skippedScenes.Count == running.Count) clockOffset += motionStep;
            foreach (var model in skipModels) model.AdvancePlayback(motionStep);
            return now + clockOffset;
        }

        private bool DrawFastForward()
        {
            if (!skipDisplay) return false;
            int depth = GUI.depth;
            Color color = GUI.color;
            GUI.depth = -2000;
            GUI.color = Color.black;
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = Color.white;
            if (skipStyle == null)
                skipStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleLeft };
            skipStyle.fontSize = Mathf.Max(12, Mathf.RoundToInt(Screen.height * .028f));
            skipStyle.normal.textColor = Color.white;
            float lineHeight = skipStyle.CalcHeight(new GUIContent(skipCaption), Screen.width - 48);
            GUI.Label(new Rect(24, Screen.height - 24f - lineHeight, Screen.width - 48, lineHeight), skipCaption, skipStyle);
            GUI.color = color;
            GUI.depth = depth;
            return true;
        }

        private void EndFastForward()
        {
            if (!skipDisplay) return;
            foreach (var scene in skippedScenes)
                foreach (var track in scene.Tracks) track.Thread.SetFastForward(false);
            skippedScenes.Clear();
            skipLines.Clear();
            skipModels.Clear();
            skipDisplay = false;
            MapSoundEffects.SetListenerVolume(savedVolume);
            Debug.Log("Fast-forward ended");
        }

        private void OnDisable()
        {
            EndFastForward();
            if (originalTimeScale.HasValue) Time.timeScale = originalTimeScale.Value;
            originalTimeScale = null;
        }
    }
}
