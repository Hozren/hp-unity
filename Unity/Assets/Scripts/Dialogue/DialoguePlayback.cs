using System;
using System.Collections.Generic;
using System.IO;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Dialogue
{
    public sealed class DialoguePlayback : MonoBehaviour
    {
        private readonly Dictionary<string, PackageExport> sounds =
            new Dictionary<string, PackageExport>(StringComparer.OrdinalIgnoreCase);
        private readonly List<AudioSource> playing = new List<AudioSource>();
        private readonly Dictionary<AudioSource, AudioClip> clips = new Dictionary<AudioSource, AudioClip>();
        private readonly Dictionary<AudioSource, string> subtitles = new Dictionary<AudioSource, string>();
        private readonly HashSet<AudioSource> cutsceneLines = new HashSet<AudioSource>();
        private DialogueTable dialogue, bump;
        private UnrealPackage package;
        private GUIStyle caption;
        private string timedGameplayCaption;
        private float timedGameplayCaptionUntil;
        private uint timedGameplayCaptionVersion;
        private Func<string> heldGameplayCaption;
        internal bool HasCutsceneSubtitle => cutsceneLines.Count > 0;
        internal const float SubtitleBorderFraction = .125f;
        private const float CaptionHeightFactor = .028f;
        private const int MinimumCaptionFontSize = 10;
        internal void BindDirector(Hp2.Cutscenes.CutsceneDirector owner)
        {
            owner.BindDialogue(this);
        }

        internal void BindGameplayCaption(Func<string> captionText) => heldGameplayCaption = captionText;

        public static DialoguePlayback GetOrCreate(GameObject owner, string gameDataRoot)
        {
            if (owner.TryGetComponent<DialoguePlayback>(out var existing)) return existing;
            var result = owner.AddComponent<DialoguePlayback>();
            result.Configure(gameDataRoot);
            return result;
        }

        public void Configure(string gameDataRoot, string language = "rus")
        {
            if (TryGetComponent<Hp2.Cutscenes.CutsceneDirector>(out var owner)) BindDirector(owner);
            string system = Path.Combine(gameDataRoot, "System");
            dialogue = DialogueTable.Load(Path.Combine(system, "HPDialog." + language));
            bump = DialogueTable.Load(Path.Combine(system, "BumpDialog." + language));
            package = UnrealPackage.Open(Path.Combine(gameDataRoot, "Sounds", "AllDialog.uax"));
            sounds.Clear();
            foreach (var item in package.Exports)
                if (package.ClassName(item) == "Sound") sounds[item.Name] = item;
        }

        public string TextFor(string id)
        {
            return LineFor(id)?.Text;
        }

        internal DialogueLine LineFor(string id) =>
            dialogue.TryGet(id, out var line) || bump.TryGet(id, out line) ? line : null;

        internal bool TryStartBump(string id, out float duration)
        {
            duration = 0f;
            if (bump == null || !bump.TryGet(id, out var line)) return false;
            if (TryStart(id, out var source, showSubtitle: false))
            {
                duration = source.clip.length;
                subtitles.Add(source, line.Text);
                return true;
            }
            duration = 3f + line.Text.Length * .01f;
            ShowTimedCaption(line.Text, duration);
            return true;
        }

        internal uint ShowTimedCaption(string text, float duration)
        {
            timedGameplayCaption = text;
            timedGameplayCaptionUntil = Time.time + duration;
            return ++timedGameplayCaptionVersion;
        }

        internal void ClearTimedCaption(uint version)
        {
            if (version == timedGameplayCaptionVersion) timedGameplayCaptionUntil = 0f;
        }

        public bool TryStart(string lineId, out AudioSource source, bool showSubtitle = true, bool cutscene = false) =>
            TryStart(lineId, out source, out _, gameObject, 1f, showSubtitle, cutscene);

        // Original PlayDialog: when the Sound export is absent, it still shows
        // the localized line and uses a text-length duration. Some Ginny and
        // other lines have no voice export in AllDialog.uax; returning false
        // here would leave a cutscene's waitfor cue pending forever.
        internal bool TryStartSilent(string lineId, out AudioSource source, bool showSubtitle, bool cutscene)
        {
            source = null;
            var line = LineFor(lineId);
            if (line == null || string.IsNullOrEmpty(line.Text)) return false;
            float duration = 3f + line.Text.Length * .01f;
            const int sampleRate = 22050;
            int samples = Mathf.Max(1, Mathf.RoundToInt(duration * sampleRate));
            var clip = AudioClip.Create(lineId + "_silent", samples, 1, sampleRate, false);
            if (!clip.SetData(new float[samples], 0))
            {
                Destroy(clip);
                return false;
            }
            source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.clip = clip;
            source.Play();
            playing.Add(source);
            clips.Add(source, clip);
            if (showSubtitle)
            {
                subtitles.Add(source, line.Text);
                if (cutscene) cutsceneLines.Add(source);
            }
            return true;
        }

        internal bool TryStart(string lineId, out AudioSource source, out DialogueAudio decoded, GameObject speaker,
            float gain, bool showSubtitle = false, bool cutscene = false)
        {
            source = null;
            decoded = null;
            PackageExport item;
            if (!speaker || package == null || !sounds.TryGetValue(lineId, out item)) return false;
            var audio = DialogueAudio.Read(package, item, speaker != gameObject);
            var samples = new float[audio.Samples.Length];
            for (int i = 0; i < samples.Length; i++)
                samples[i] = Mathf.Clamp(audio.Samples[i] * (gain / 32768f), -1f, 1f);
            var clip = AudioClip.Create(lineId, samples.Length / audio.Channels, audio.Channels, audio.SampleRate, false);
            if (!clip.SetData(samples, 0))
            {
                Destroy(clip);
                return false;
            }
            decoded = audio;
            source = speaker.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.clip = clip;
            source.Play();
            playing.Add(source);
            clips.Add(source, clip);
            DialogueLine line;
            if (showSubtitle && (dialogue.TryGet(lineId, out line) || bump.TryGet(lineId, out line)))
            {
                subtitles.Add(source, line.Text);
                if (cutscene) cutsceneLines.Add(source);
            }
            return true;
        }

        private void LateUpdate()
        {
            for (int i = playing.Count - 1; i >= 0; i--)
            {
                var source = playing[i];
                if (source && (source.isPlaying || AudioListener.pause)) continue;
                ReleaseAt(i);
            }
        }

        internal void Stop(AudioSource source)
        {
            int index = playing.IndexOf(source);
            if (index >= 0) ReleaseAt(index);
        }

        private void ReleaseAt(int index)
        {
            var source = playing[index];
            subtitles.Remove(source);
            cutsceneLines.Remove(source);
            playing.RemoveAt(index);
            Destroy(clips[source]);
            clips.Remove(source);
            if (source)
            {
                source.Stop();
                Destroy(source);
            }
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || HasCutsceneSubtitle ||
                Hp2.Player.CampaignPauseMenu.BlocksGameplayInput) return;
            string text = GameplayCaption();
            if (string.IsNullOrEmpty(text)) return;
            float height = Screen.height * SubtitleBorderFraction;
            float top = Screen.height - height;
            var previous = GUI.color;
            GUI.color = Color.black;
            GUI.DrawTexture(new Rect(0, top, Screen.width, height), Texture2D.whiteTexture);
            GUI.color = previous;
            EnsureCaption();
            caption.fontSize = PreferredCaptionFontSize();
            DrawCaptionLine(text, top + 1f);
        }

        private string GameplayCaption()
        {
            for (int i = playing.Count - 1; i >= 0; i--)
            {
                var source = playing[i];
                if (!cutsceneLines.Contains(source) && subtitles.TryGetValue(source, out var text) &&
                    !string.IsNullOrEmpty(text)) return text;
            }
            if (Time.time < timedGameplayCaptionUntil) return timedGameplayCaption;
            return heldGameplayCaption?.Invoke();
        }

        internal void DrawCutsceneText(float height)
        {
            if (cutsceneLines.Count == 0) return;
            EnsureCaption();
            caption.fontSize = PreferredCaptionFontSize();
            float width = Mathf.Max(1, Screen.width - 16);
            float total = CutsceneTextHeight(width);
            while (total > height && caption.fontSize > MinimumCaptionFontSize)
            {
                caption.fontSize--;
                total = CutsceneTextHeight(width);
            }
            float y = Screen.height - height + 1f;
            foreach (var pair in subtitles)
                if (cutsceneLines.Contains(pair.Key)) y += DrawCaptionLine(pair.Value, y);
        }

        private int PreferredCaptionFontSize() =>
            Mathf.Max(MinimumCaptionFontSize, Mathf.RoundToInt(Screen.height * CaptionHeightFactor));

        private float CutsceneTextHeight(float width)
        {
            float total = 0f;
            foreach (var pair in subtitles)
                if (cutsceneLines.Contains(pair.Key))
                    total += caption.CalcHeight(new GUIContent(pair.Value), width);
            return total;
        }

        private void EnsureCaption()
        {
            if (caption != null) return;
            caption = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.UpperCenter,
                wordWrap = true
            };
            caption.normal.textColor = new Color32(127, 127, 255, 255);
        }

        private float DrawCaptionLine(string text, float y)
        {
            EnsureCaption();
            float width = Mathf.Max(1, Screen.width - 16);
            var content = new GUIContent(text);
            float lineHeight = caption.CalcHeight(content, width);
            GUI.Label(new Rect(8, y, width, lineHeight), content, caption);
            return lineHeight;
        }

        private void OnDestroy()
        {
            for (int i = playing.Count - 1; i >= 0; i--) ReleaseAt(i);
        }
    }
}
