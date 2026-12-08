using System;
using System.IO;
using Hp2.Actors;
using Hp2.Packages;
using Hp2.Preview;
using UnityEngine;

namespace Hp2.Cutscenes.Editor
{
    public static class CutsceneDirectorCheck
    {
        public static void Run()
        {
            string root = Path.Combine(Application.dataPath, "../../GameData");
            var map = UnrealPackage.Open(Path.Combine(root, "Maps", "Quidditch_Intro.unr"));
            var state = new CampaignState(Path.Combine(root, "System", "FrontEnd.ini"));
            string tag = null;
            foreach (var e in map.Exports)
            {
                if (map.ClassName(e) != "CutScene") continue;
                var p = ActorProperties.Read(map, e);
                if (string.Equals(p.FileName, "00309QuidditchSlyInter", StringComparison.OrdinalIgnoreCase))
                    tag = p.Tag;
            }
            var host = new GameObject("Cutscene verification");
            try
            {
                var movement = host.AddComponent<PreviewMovement>();
                string firstEvent = null;
                var director = CutsceneDirector.Install(map, host.transform, name =>
                {
                    if (firstEvent == null) firstEvent = name;
                    return false;
                }, state);
                if (!director.SendTrigger(tag)) throw new InvalidDataException("CutScene tag unresolved: " + tag);
                director.Advance(0);
                if (!string.Equals(firstEvent, "Silence", StringComparison.OrdinalIgnoreCase) ||
                    movement.enabled || state.Current != "GState040")
                    throw new InvalidDataException("CutScene state, capture or script event failed");
                string lessonTag = null;
                Vector3? expected = null;
                foreach (var actor in map.Exports)
                {
                    string type = map.ClassName(actor);
                    if (type != "CutScene" && type != "CutMark") continue;
                    var properties = ActorProperties.Read(map, actor);
                    if (string.Equals(properties.FileName, "00307QuidditchTut3", StringComparison.OrdinalIgnoreCase))
                        lessonTag = properties.Tag;
                    if (string.Equals(properties.CutName, "HarryLessonStartLoc", StringComparison.OrdinalIgnoreCase))
                        expected = properties.Position;
                }
                if (lessonTag == null || !expected.HasValue) throw new InvalidDataException("Missing original lesson marker or script");
                var player = new GameObject("Test player");
                player.transform.SetParent(host.transform, false);
                player.AddComponent<CharacterController>();
                if (!director.SendTrigger(lessonTag)) throw new InvalidDataException("Lesson event missing");
                director.Advance(1);
                if (Vector3.Distance(player.transform.position, expected.Value) > .001f)
                    throw new InvalidDataException("Authored teleport destination differs from controller position");
                Debug.Log($"Lesson teleport passed at {expected.Value}");
                Debug.Log($"Director check passed: map tag {tag}, event {firstEvent}, state {state.Current}");
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }
    }
}

