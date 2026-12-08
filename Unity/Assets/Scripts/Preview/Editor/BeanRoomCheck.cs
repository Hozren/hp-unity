using System.IO;
using Hp2.Actors;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Preview.Editor
{
    public static class BeanRoomCheck
    {
        public static void VerifyExits()
        {
            var map = UnrealPackage.Open(Path.GetFullPath(Path.Combine(Application.dataPath, "../../GameData/Maps/BeanRewardRoom.unr")));
            foreach (var test in new[] { ("GState035","Grounds_hub.unr"), ("GState065","GrandStaircase_hub.unr"),
                ("GState100","transition.unr"), ("GState000","EntryHall_Hub.unr") })
            {
                var exits = MapTransitions.Read(map, test.Item1).FindAll(e => e.Tag == "EndLevel");
                if (exits.Count != 1 || !exits[0].Destination.Equals(test.Item2,System.StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Unexpected bean room destination for " + test.Item1);
                Debug.Log($"Verified {test.Item1} bean room exit to {exits[0].Destination}");
            }
        }
    }
}
