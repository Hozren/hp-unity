using System;
using System.IO;
using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Packages;
using Hp2.Preview;
using UnityEngine;

namespace Hp2.Spells.Editor
{
    public static class SpellCheck
    {
        public static void VerifyWillow(MapPreview session)
        {
            var map = UnrealPackage.Open(session.MapPath);
            var item = Array.Find(map.Exports, e => e.Name == "spellTrigger2" && map.ClassName(e) == "spellTrigger");
            var p = ActorProperties.Read(map, item);
            if (p.Tag != "SaveRon" || p.Event != "RonFree" || p.VulnerableToSpell != 13 ||
                p.InitiallyActive || !p.OnceOnly)
                throw new InvalidDataException("Unexpected Willow spell gate");
            var spells = session.GetComponentInChildren<SpellInteraction>();
            var director = session.GetComponentInChildren<CutsceneDirector>();
            const float clearance = .5f;
            var ray = new Ray(p.Position - Vector3.right * (p.CollisionRadius + clearance), Vector3.right);
            int before = director.ActiveScripts;
            // An inactive switch still accepts a locked projectile, but rejects its touch.
            if (!spells.Cast(ray, 0, out string target) || target != item.Name)
                throw new InvalidDataException("Willow spell gate not targetable");
            spells.Advance(.25);
            if (director.ActiveScripts != before || spells.FlyingCount != 0 || !session.SendTrigger(p.Tag))
                throw new InvalidDataException("Willow spell gate activation failed");
            if (!spells.Cast(ray, .5, out target)) throw new InvalidDataException("Could not launch cover probe");
            // Place a test wall between the cast origin and the cylinder after launch.
            var cover = new GameObject("Projectile occlusion probe");
            cover.transform.SetParent(spells.transform, false);
            cover.transform.position = ray.origin + ray.direction * .25f;
            var wall = cover.AddComponent<BoxCollider>();
            wall.size = new Vector3(.05f, 1f, 1f);
            Physics.SyncTransforms();
            try
            {
                spells.Advance(.75);
                if (director.ActiveScripts != before || spells.FlyingCount != 0 || spells.Cast(ray, .8, out _))
                    throw new InvalidDataException("Willow projectile crossed cover");
            }
            finally
            {
                cover.SetActive(false);
                UnityEngine.Object.Destroy(cover);
                Physics.SyncTransforms();
            }
            if (!spells.Cast(ray, 1, out target) || target != item.Name)
                throw new InvalidDataException("Willow Flipendo launch failed");
            spells.Advance(1.01); // 0.127 m at 500 UU/s, versus 0.4492 m to the expanded cylinder.
            if (director.ActiveScripts != before || spells.FlyingCount != 1)
                throw new InvalidDataException("Willow spell hit prematurely");
            // Fire a second, later shot at the same still-live single-use actor.
            // Once the first hits, it loses its collision cylinder.
            if (!spells.Cast(ray, 1.02, out _)) throw new InvalidDataException("Second launch failed");
            spells.Advance(1.1);
            if (director.ActiveScripts != before + 1 || spells.FlyingCount != 1 || spells.Cast(ray, 2, out _))
                throw new InvalidDataException("Willow projectile did not dispatch RonFree exactly once");
            // Isolate the remaining shot from BSP so its original eight-second lifetime
            // can be measured without an intervening hit.
            var bsp = session.GetComponentInChildren<MeshCollider>();
            bsp.enabled = false;
            try
            {
                spells.Advance(8.99);
                if (spells.FlyingCount != 1) throw new InvalidDataException("Spell expired before eight seconds");
                spells.Advance(9.03);
                if (spells.FlyingCount != 0 || director.ActiveScripts != before + 1)
                    throw new InvalidDataException("Expired shot redelivered an event");
            }
            finally { bsp.enabled = true; }
            Debug.Log("Spell check passed: SaveRon activated; Flipendo still in flight at 10 ms, RonFree delivered once by 100 ms.");
        }
    }
}



