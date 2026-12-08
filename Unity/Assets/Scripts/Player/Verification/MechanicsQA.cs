using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using Hp2.Preview;
using Hp2.Cutscenes;
using Hp2.Player;
using Hp2.Spells;

// Small scripted driver for the mechanics verification runs (goal 12). It only
// activates when HP2_MECH_QA_FILE is set, so normal builds are unaffected.
public class MechanicsQA : MonoBehaviour
{
    private static string file, shotDir;
    private static MapPreview m, lastMap;
    private static PreviewMovement h;
    private static CharacterController body;
    private static CutsceneDirector dir;
    private static SpellInteraction sp;
    private static StandardFollowCamera follow;
    private static readonly Queue<string> queue = new Queue<string>();
    private static string cmd;
    private static float since, lastHealthLog;
    private static BindingFlags bf = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private static string castPrefix;
    private static List<string> castNames = new List<string>();
    private static int castIndex;
    private static float castAt;
    private static Vector2 moveAxes;
    private static Vector3 jumpStart;
    private static float jumpApex, jumpSpeed;
    private static string jumpClip;
    private static bool jumpSent;
    private static Transform approachedNpc;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        file = Environment.GetEnvironmentVariable("HP2_MECH_QA_FILE");
        if (file != null)
        {
            shotDir = Path.GetDirectoryName(file);
            DontDestroyOnLoad(new GameObject("Mechanics QA input").AddComponent<MechanicsQA>());
        }
    }

    private void Update() => Tick();

    private static void Attach()
    {
        m = FindFirstObjectByType<MapPreview>();
        if (!m) return;
        if (m != lastMap)
        {
            lastMap = m;
            Debug.Log("MECH MAP " + Path.GetFileName(m.MapPath) + " state=" + m.State.Current);
        }
        h = m.GetComponentInChildren<PreviewMovement>();
        body = h ? h.GetComponent<CharacterController>() : null;
        dir = m.GetComponentInChildren<CutsceneDirector>();
        sp = m.GetComponentInChildren<SpellInteraction>();
        follow = m.GetComponentInChildren<StandardFollowCamera>();
        if (h) h.ReplayInput = true;
        if (sp) sp.ReplayInput = true;
    }

    private static void Tick()
    {
        try
        {
            Attach();
            if (!m || !h || !body) return;
            if (dir && dir.ActiveScripts > 0 && (cmd == null || !(cmd.StartsWith("wait") || cmd.StartsWith("shot"))))
            {
                h.ApplyInput(Vector2.zero, false, 0, 0, Mathf.Min(Time.deltaTime, .035f));
                return;
            }
            if (File.Exists(file))
            {
                var lines = File.ReadAllLines(file);
                File.Delete(file);
                queue.Clear(); cmd = null;
                foreach (var line in lines) if (line.Trim() != "") queue.Enqueue(line.Trim());
            }
            if (cmd == null && queue.Count > 0)
            {
                cmd = queue.Dequeue();
                since = Time.time;
                Debug.Log("MECH CMD " + cmd + " pos=" + h.transform.position);
                if (!Begin(cmd)) return;
            }
            if (cmd == null)
            {
                h.ApplyInput(Vector2.zero, false, 0, 0, Mathf.Min(Time.deltaTime, .035f));
                return;
            }
            Run(cmd);
        }
        catch (Exception error)
        {
            Debug.LogException(error);
            cmd = null; queue.Clear();
        }
    }

    private static bool Begin(string text)
    {
        var words = text.Split(' ');
        switch (words[0])
        {
            case "tp":
                body.enabled = false;
                h.transform.position = new Vector3(float.Parse(words[1]), float.Parse(words[2]), float.Parse(words[3]));
                body.enabled = true;
                cmd = null;
                return false;
            case "shot":
                if (shotDir != null)
                {
                    string path = Path.Combine(shotDir, words[1] + ".png");
                    ScreenCapture.CaptureScreenshot(path);
                    Debug.Log("MECH SHOT " + path);
                }
                cmd = null;
                return false;
            case "aim":
                if (sp != null) Debug.Log("MECH AIM " + words[1] + " hit=" + sp.CastFromActor(words[1], h.transform.position + Vector3.up * .4f));
                cmd = null;
                return false;
            case "aimhold":
                sp?.ApplyInput(true, false);
                cmd = null;
                return false;
            case "aimrelease":
                sp?.ApplyInput(false, true);
                cmd = null;
                return false;
            case "learn":
                m.State.LearnSpell(byte.Parse(words[1]));
                Debug.Log("MECH LEARN " + words[1]);
                cmd = null;
                return false;
            case "trigger":
                m.SendTrigger(words[1]);
                Debug.Log("MECH TRIGGER " + words[1]);
                cmd = null;
                return false;
            case "health":
                Debug.Log("MECH HEALTH " + m.State.Health);
                cmd = null;
                return false;
            case "beans":
                Debug.Log("MECH BEANS " + m.State.BeanCount);
                cmd = null;
                return false;
            case "spawners":
                foreach (var spawner in FindObjectsByType<GenericSpellSpawner>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    Debug.Log("MECH SPAWNER " + spawner.name + " " + spawner.CaptureCheckpoint());
                cmd = null;
                return false;
            case "spiders":
                foreach (var field in FindObjectsByType<ForestSpiders>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    Debug.Log("MECH SPIDERFIELD " + field.name + " pos=" + field.transform.position.ToString("F2"));
                cmd = null;
                return false;
            case "gnomes":
                foreach (var gnome in FindObjectsByType<GnomeAI>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    Debug.Log("MECH GNOME " + gnome.name + " pos=" + gnome.transform.position.ToString("F2") +
                        " dist=" + Vector3.Distance(gnome.transform.position, h.transform.position).ToString("F2"));
                cmd = null;
                return false;
            case "pixies":
                foreach (var pixie in FindObjectsByType<PixieAI>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    Debug.Log("MECH PIXIE " + pixie.name + " pos=" + pixie.transform.position.ToString("F2") +
                        " dist=" + Vector3.Distance(pixie.transform.position, h.transform.position).ToString("F2"));
                cmd = null;
                return false;
            case "crabs":
                foreach (Transform item in m.transform)
                    if (item.name.StartsWith("firecrab", StringComparison.OrdinalIgnoreCase) ||
                        item.name.StartsWith("orangesnail", StringComparison.OrdinalIgnoreCase))
                        Debug.Log("MECH CRAB " + item.name + " pos=" + item.position.ToString("F2") +
                            " dist=" + Vector3.Distance(item.position, h.transform.position).ToString("F2"));
                cmd = null;
                return false;
            case "targets":
                foreach (var target in Targets())
                {
                    string name = TargetName(target);
                    if (name == null || (words.Length > 1 && !name.StartsWith(words[1], StringComparison.OrdinalIgnoreCase))) continue;
                    Debug.Log("MECH TARGET " + name + " " + TargetPosition(target).ToString("F2"));
                }
                cmd = null;
                return false;
            case "staticmovers":
                foreach (var mover in FindObjectsByType<MoverBrush>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    if (mover.GetComponentInParent<ToggleMover>() != null) continue;
                    var renderer = mover.GetComponent<MeshRenderer>();
                    string texture = renderer && renderer.sharedMaterial && renderer.sharedMaterial.mainTexture ? renderer.sharedMaterial.mainTexture.name : "none";
                    Debug.Log("MECH MOVER " + mover.name + " pos=" + mover.transform.position.ToString("F2") +
                        " tex=" + texture + " shader=" + (renderer && renderer.sharedMaterial ? renderer.sharedMaterial.shader.name : "none"));
                }
                cmd = null;
                return false;
            case "lookat":
                LookAt(new Vector3(float.Parse(words[1]), float.Parse(words[2]), float.Parse(words[3])));
                cmd = null;
                return false;
            case "cut":
                int cut = 0;
                foreach (var target in Targets())
                {
                    string name = TargetName(target);
                    if (name == null || !name.StartsWith(words[1], StringComparison.OrdinalIgnoreCase)) continue;
                    var onHit = target.GetType().GetField("OnHit", bf)?.GetValue(target) as Delegate;
                    if (onHit == null) continue;
                    onHit.DynamicInvoke(Time.timeAsDouble);
                    cut++;
                }
                Debug.Log("MECH CUT " + words[1] + " count=" + cut);
                cmd = null;
                return false;
            case "castall":
                castPrefix = words[1];
                castNames = Targets().Select(TargetName).Where(n => n != null && n.StartsWith(castPrefix, StringComparison.OrdinalIgnoreCase)).ToList();
                castIndex = 0; castAt = 0;
                Debug.Log("MECH CASTALL " + castPrefix + " count=" + castNames.Count);
                return true;
            case "move":
                moveAxes = new Vector2(float.Parse(words[1]), float.Parse(words[2]));
                Debug.Log("MECH MOVE start pos=" + h.transform.position.ToString("F3") + " axes=" + moveAxes);
                return true;
            case "npc":
                approachedNpc = null;
                return true;
            case "jump":
                moveAxes = new Vector2(float.Parse(words[1]), float.Parse(words[2]));
                jumpStart = h.transform.position;
                jumpApex = jumpStart.y;
                jumpSent = false;
                return true;
            case "pos":
                Debug.Log("MECH POS " + h.transform.position.ToString("F3") + " ground=" + body.isGrounded);
                cmd = null;
                return false;
            case "wait":
            case "stop":
                return true;
            default:
                Debug.Log("MECH STATUS pos=" + h.transform.position + " health=" + m.State.Health);
                cmd = null;
                return false;
        }
    }

    private static void Run(string text)
    {
        var words = text.Split(' ');
        if (words[0] == "wait")
        {
            h.ApplyInput(Vector2.zero, false, 0, 0, Mathf.Min(Time.deltaTime, .035f));
            if (Time.time - lastHealthLog > 2f)
            {
                lastHealthLog = Time.time;
                Debug.Log("MECH WAIT health=" + m.State.Health + " pos=" + h.transform.position.ToString("F2"));
            }
            if (Time.time - since >= float.Parse(words[1])) cmd = null;
            return;
        }
        if (words[0] == "stop") { Application.Quit(0); return; }
        if (words[0] == "jump")
        {
            float delta = Mathf.Min(Time.deltaTime, .035f);
            h.ApplyInput(moveAxes, !jumpSent, 0f, 0f, delta);
            if (!jumpSent)
            {
                jumpClip = h.GetComponent<Hp2.Models.PlayableHarryVisual>()?.ActiveMotion;
                jumpSpeed = Vector3.ProjectOnPlane(h.transform.position - jumpStart, Vector3.up).magnitude / delta;
                jumpSent = true;
            }
            jumpApex = Mathf.Max(jumpApex, h.transform.position.y);
            if (body.isGrounded || Time.time - since > 2f)
            {
                Debug.Log($"MECH JUMP clip={jumpClip} speed={jumpSpeed:F3} rise={jumpApex - jumpStart.y:F3} landed={body.isGrounded}");
                cmd = null;
            }
            return;
        }
        if (words[0] == "move")
        {
            h.ApplyInput(moveAxes, false, 0, 0, Mathf.Min(Time.deltaTime, .035f));
            if (Time.time - since >= float.Parse(words[3]))
            {
                Debug.Log("MECH MOVE end pos=" + h.transform.position.ToString("F3"));
                cmd = null;
            }
            return;
        }
        if (words[0] == "npc")
        {
            ApproachNpc(words[1], float.Parse(words[2]));
            return;
        }
        if (words[0] == "castall")
        {
            h.ApplyInput(Vector2.zero, false, 0, 0, Mathf.Min(Time.deltaTime, .035f));
            if (Time.time >= castAt)
            {
                if (castIndex >= castNames.Count) { cmd = null; return; }
                castAt = Time.time + .55f;
                string name = castNames[castIndex++];
                bool hit = sp != null && sp.CastFromActor(name, h.transform.position + Vector3.up * .4f);
                Debug.Log("MECH CAST " + name + " hit=" + hit);
            }
            if (Time.time - since > 40f) cmd = null;
        }
    }

    private static void ApproachNpc(string prefix, float seconds)
    {
        var root = m.transform.Find(Path.GetFileNameWithoutExtension(m.MapPath));
        if (!approachedNpc && root)
        {
            float closest = 40f * 40f;
            foreach (Transform actor in root)
            {
                if (!actor.gameObject.activeInHierarchy || !actor.name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    continue;
                Vector3 offset = actor.position - h.transform.position;
                if (Mathf.Abs(offset.y) > body.height || offset.sqrMagnitude >= closest ||
                    !actor.GetComponentInChildren<Hp2.Models.CharacterModel>()) continue;
                approachedNpc = actor;
                closest = offset.sqrMagnitude;
            }
            if (approachedNpc) Debug.Log($"MECH NPC target {approachedNpc.name} at={approachedNpc.position:F3}");
        }

        float dt = Mathf.Min(Time.deltaTime, .035f);
        if (approachedNpc && follow)
        {
            Vector3 gap = approachedNpc.position - h.transform.position;
            float yaw = Mathf.Atan2(gap.x, gap.z) * Mathf.Rad2Deg;
            float gain = (float)follow.GetType().GetField("rotSpeed", bf).GetValue(follow) * .5f;
            if (gain > .0001f) h.ApplyInput(Vector2.up, false, Mathf.DeltaAngle(follow.OrbitYaw, yaw) / gain, 0, dt);
        }
        else h.ApplyInput(Vector2.zero, false, 0, 0, dt);

        if (Time.time - since < seconds) return;
        Debug.Log($"MECH NPC finish {(approachedNpc ? approachedNpc.name : "missing")} player={h.transform.position:F3} grounded={body.isGrounded}");
        cmd = null;
    }

    private static void LookAt(Vector3 point)
    {
        if (!follow) return;
        var delta = point - follow.LookAt;
        float yaw = Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg;
        float pitch = Mathf.Atan2(delta.y, new Vector2(delta.x, delta.z).magnitude) * Mathf.Rad2Deg;
        float gain = (float)follow.GetType().GetField("rotSpeed", bf).GetValue(follow) * .5f;
        float desired = (float)follow.GetType().GetField("desiredPitch", bf).GetValue(follow);
        h.ApplyInput(Vector2.zero, false, Mathf.DeltaAngle(follow.OrbitYaw, yaw) / gain, (pitch - desired) / gain, .018f);
        follow.MoveCamera(1);
        Debug.Log("MECH LOOKAT " + point.ToString("F2") + " yaw=" + yaw.ToString("F1") + " pitch=" + pitch.ToString("F1"));
    }

    private static IEnumerable<object> Targets()
    {
        if (sp == null) return Enumerable.Empty<object>();
        var list = (IEnumerable)sp.GetType().GetField("targets", bf).GetValue(sp);
        return list.Cast<object>();
    }

    private static string TargetName(object target) => (string)target.GetType().GetField("Name", bf).GetValue(target);
    private static Vector3 TargetPosition(object target) => (Vector3)target.GetType().GetProperty("Position", bf).GetValue(target);
}
