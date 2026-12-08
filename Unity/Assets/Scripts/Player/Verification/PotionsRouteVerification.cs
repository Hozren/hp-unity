using System;
using Hp2.Preview;
using Hp2.Spells;
using UnityEngine;

namespace Hp2.Player.Verification
{
    internal sealed partial class WillowRouteVerification
    {
        private readonly bool verifyPotions = Array.IndexOf(Environment.GetCommandLineArgs(), "--verify-potions-route") >= 0;
        private int potionsPoint;
        private bool openedChest;
        // Hermione's patrol from HermToPotionsStart to the classroom threshold.
        private static readonly Vector2[] ClassroomRoute =
        {
            new Vector2(-48.17f,5.94f), new Vector2(-47.31f,-16.79f), new Vector2(-30.41f,-20.42f),
            new Vector2(-28.13f,-28.49f), new Vector2(-27.7f,-40.01f), new Vector2(-28.16f,-57.75f),
            new Vector2(-39.36f,-59.59f), new Vector2(-40.48f,-69.3f), new Vector2(-35.3f,-80.38f),
            new Vector2(-24.33f,-82.75f), new Vector2(-21.67f,-101.24f), new Vector2(-11.52f,-113f)
        };

        private void PlayPotionsLesson()
        {
            if (!movement)
            {
                movement = preview.GetComponentInChildren<PreviewMovement>(true);
                spells = preview.GetComponentInChildren<SpellInteraction>(true);
                eyes = movement.GetComponentInChildren<Camera>();
                movement.ReplayInput = spells.ReplayInput = true;
            }
            if (!movement.enabled) return;
            if (preview.State.ObjectiveId == "PC_Hry_GoToPotions2_03" && potionsPoint < ClassroomRoute.Length)
            {
                var point = ClassroomRoute[potionsPoint];
                if (Walk(new Vector3(point.x,0,point.y),false)) potionsPoint++;
                return;
            }
            if (potionsPoint == 0 || preview.State.WiggenwellPotions > 0) return;
            if (!openedChest)
            {
                openedChest = AimAndCast(new Vector3(4.01f,-12.32f,-113.38f));
                return;
            }
            if (preview.State.WiggenBark > 0 && preview.State.FlobberMucus > 0)
            {
                Walk(new Vector3(3.27f,-12.63f,-120.57f),false);
                return;
            }
            foreach (var item in preview.GetComponentsInChildren<Rigidbody>())
                if (item.name == "WiggentreeBark_BAfalse" || item.name == "FlobberwormMucus_BAfalse")
                {
                    Walk(item.position,false);
                    return;
                }
        }
    }
}
