using System;
using System.Collections.Generic;
using System.IO;
using Hp2.Cutscenes;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Player.Editor
{
    public static class NewGameCheck
    {
        public static void Run()
        {
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, "../../GameData"));
            var map = UnrealPackage.Open(Path.Combine(root, "Maps", "PrivetDr.unr"));
            var state = new CampaignState(Path.Combine(root, "System", "FrontEnd.ini"));
            CheckOpening(map, state, "00001PrivetIntro.int");
            if (!state.TryExecute("Harry ChangeGameState GState010"))
                throw new InvalidDataException("Could not reach second observed state");
            CheckOpening(map, state, "00001PrivetIntroPart3.int");
            Debug.Log("New game check passed: PrivetDr selects its original opening by load state.");
        }

        private static void CheckOpening(UnrealPackage map, CampaignState state, string expected)
        {
            var root = new GameObject("PrivetDr load verification");
            var played = new List<string>();
            Application.LogCallback observe = (message, trace, type) =>
            {
                const string prefix = "Level-start cutscene ";
                if (message.StartsWith(prefix, StringComparison.Ordinal)) played.Add(message.Substring(prefix.Length));
            };
            Application.logMessageReceived += observe;
            try
            {
                var director = CutsceneDirector.Install(map, root.transform, tag => false, state);
                if (director.SendTrigger("CutScene")) throw new InvalidDataException("Load-only cutscene accepted event");
                director.ScheduleLevelStart(0);
                director.Advance(.19);
                if (director.ActiveScripts != 0) throw new InvalidDataException("Cutscene started early");
                director.Advance(.21);
                if (director.ActiveScripts != 1 || played.Count != 1 || played[0] != expected)
                    throw new InvalidDataException("Wrong level-start cutscene for " + state.Current);
            }
            finally
            {
                Application.logMessageReceived -= observe;
                UnityEngine.Object.DestroyImmediate(root);
            }
        }
    }
}
