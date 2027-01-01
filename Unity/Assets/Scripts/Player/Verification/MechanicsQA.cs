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
    private static bool savedChallengeTally;
    private static int fixedTimeFrames;
    private static float previousCaptureStep;
    private static BindingFlags bf = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private static string castPrefix;
    private static List<string> castNames = new List<string>();
    private static int castIndex;
    private static float castAt;
    private static Vector2 moveAxes;
    private static Vector3 jumpStart;
    private static float jumpApex, jumpSpeed;
    private static string jumpClip;
    private static bool jumpSent, jumpMounted;
    private static bool released;
    private static Transform approachedNpc;
    private static Hp2.Models.CharacterModel stairNpc;
    private static readonly bool traceMount = Environment.GetEnvironmentVariable("HP2_MOUNT_TRACE") != null;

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

    private void Update()
    {
        if (fixedTimeFrames > 0 && --fixedTimeFrames == 0) Time.captureDeltaTime = previousCaptureStep;
        Tick();
    }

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
            if (released) return;
            Attach();
            if (!m || !h || !body) return;
            if (!savedChallengeTally && dir && dir.ChallengeTallyInProgress &&
                Environment.GetEnvironmentVariable("HP2_MECH_SAVE_CHALLENGE_TALLY") == "1")
            {
                savedChallengeTally = true;
                m.SaveBook();
                Debug.Log("MECH saved challenge tally");
                Application.Quit(0);
                return;
            }
            if (dir && dir.ActiveScripts > 0 && (cmd == null || !(cmd.StartsWith("wait") || cmd.StartsWith("shot"))))
            {
                if (Environment.GetEnvironmentVariable("HP2_MECH_SKIP_INTRO") == "1") dir.StartFastForward();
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
            case "enemy":
                EnemyVerification.Inspect(m.transform, words, shotDir);
                cmd = null;
                return false;
            case "nearactor":
            {
                var actor = EnemyVerification.Actor(m.transform, words[1]);
                var offset = new Vector3(float.Parse(words[2]), float.Parse(words[3]), float.Parse(words[4]));
                body.enabled = false;
                h.transform.position = actor.position + offset;
                body.enabled = true;
                LookAt(actor.position);
                cmd = null;
                return false;
            }
            case "combatroll":
                EnemyVerification.Pattern = int.Parse(words[1]);
                cmd = null;
                return false;
            case "capturestep":
            {
                float step = float.Parse(words[1]);
                int frames = int.Parse(words[2]);
                if (!float.IsFinite(step)) throw new ArgumentException("capturestep requires a finite frame duration");
                if (fixedTimeFrames == 0) previousCaptureStep = Time.captureDeltaTime;
                Time.captureDeltaTime = Mathf.Clamp(step, .001f, .5f);
                fixedTimeFrames = Mathf.Clamp(frames, 1, 12);
                cmd = null;
                return false;
            }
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
                if (sp != null)
                {
                    string targetName = text.Substring(4).Trim();
                    Debug.Log("MECH AIM " + targetName + " hit=" + sp.CastFromActor(targetName, h.transform.position + Vector3.up * .4f));
                }
                cmd = null;
                return false;
            case "duelselect":
                m.GetComponentInChildren<DuelEncounter>()?.SelectSpell(int.Parse(words[1]) - 1);
                cmd = null;
                return false;
            case "duelstate":
                m.GetComponentInChildren<DuelEncounter>()?.ReportDefenceForVerification();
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
            case "aimtap":
                sp?.ApplyInput(true, true);
                cmd = null;
                return false;
            case "eyebeamstate":
                m.GetComponentInChildren<BasiliskEncounter>()?.ReportEyeSpellForVerification();
                cmd = null;
                return false;
            case "swordstate":
                sp?.ReportSwordForVerification();
                cmd = null;
                return false;
            case "swordshot":
                var basilisk = m.GetComponentInChildren<BasiliskEncounter>();
                if (basilisk) basilisk.ReplaySwordIfExposed();
                else
                {
                    Debug.Log("MECH SWORD outside chamber");
                    while (queue.Count > 0 && (queue.Peek() == "swordshot" || queue.Peek() == "wait .55"))
                        queue.Dequeue();
                }
                cmd = null;
                return false;
            case "wandstate":
                sp?.ReportWandForVerification();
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
            case "hurt":
                MapSavePoints.Current?.Hurt(int.Parse(words[1]));
                cmd = null;
                return false;
            case "save":
                m.SaveBook();
                cmd = null;
                return false;
            case "beans":
                Debug.Log("MECH BEANS " + m.State.BeanCount);
                cmd = null;
                return false;
            case "pawnparticles":
                foreach (var emitter in m.GetComponentsInChildren<OriginalParticleEmitter>())
                {
                    var owner = emitter.Pawn;
                    if (!owner || (words.Length > 1 && !owner.name.StartsWith(words[1], StringComparison.OrdinalIgnoreCase))) continue;
                    Debug.Log($"MECH PAWN PARTICLES {owner.name} {emitter.name} active={owner.gameObject.activeInHierarchy}" +
                              $" live={emitter.LiveCount} owner={owner.position.ToString("F3")}" +
                              $" offset={(emitter.transform.position - owner.position).ToString("F3")}");
                }
                cmd = null;
                return false;
            case "spongifypads":
                h.SpongifyPads?.ReportForVerification(words.Length > 1 ? words[1] : "");
                cmd = null;
                return false;
            case "pickupwall":
                var scene = m.GetComponentInChildren<MapSceneContents>();
                var pickup = scene ? scene.transform.Find(words[1]) : null;
                var camera = h.GetComponentInChildren<Camera>();
                if (pickup && camera)
                {
                    var towardCamera = (camera.transform.position - pickup.position).normalized;
                    var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    wall.name = "Pickup wall fixture";
                    wall.transform.SetParent(scene.transform, false);
                    wall.transform.SetPositionAndRotation(pickup.position + towardCamera * .8f,
                        Quaternion.LookRotation(towardCamera));
                    wall.transform.localScale = new Vector3(4f, 4f, .09f);
                    wall.AddComponent<MoverBrush>();
                    Physics.SyncTransforms();
                    Debug.Log($"MECH PICKUP WALL {pickup.name} center={wall.transform.position:F3}");
                }
                cmd = null;
                return false;
            case "peeves":
                m.GetComponentInChildren<MapSceneContents>()?.Peeves?.ReportForVerification();
                cmd = null;
                return false;
            case "mapfx":
                foreach (var emitter in m.GetComponentsInChildren<OriginalParticleEmitter>())
                {
                    if (!emitter.Placed || (words.Length > 1 && !emitter.name.StartsWith(words[1], StringComparison.OrdinalIgnoreCase))) continue;
                    Debug.Log($"MECH MAP FX {emitter.name} emits={emitter.Emitting} live={emitter.LiveCount}" +
                              $" euler={emitter.transform.localEulerAngles.ToString("F2")}");
                }
                cmd = null;
                return false;
            case "fxemit":
                var effects = m.GetComponentInChildren<MapParticleEffects>();
                Debug.Log($"MECH FX EMIT {words[1]} {words[2]} handled={effects && effects.SetEmission(words[1], words[2] == "on")}");
                cmd = null;
                return false;
            case "fxappearance":
                foreach (var emitter in m.GetComponentsInChildren<OriginalParticleEmitter>())
                {
                    if (!emitter.Placed || !emitter.name.Equals(words[1], StringComparison.OrdinalIgnoreCase)) continue;
                    var particles = new ParticleSystem.Particle[emitter.LiveCount];
                    int count = emitter.ReadParticles(particles);
                    for (int i = 0; i < count; i++)
                    {
                        var particle = particles[i];
                        var color = particle.startColor;
                        Debug.Log(FormattableString.Invariant($"MECH FX SAMPLE {emitter.name} seed={particle.randomSeed} age={particle.startLifetime - particle.remainingLifetime:F5} life={particle.startLifetime:F5} rgba={color.r},{color.g},{color.b},{color.a} size={particle.startSize3D.x:F5},{particle.startSize3D.y:F5}"));
                    }
                }
                cmd = null;
                return false;
            case "fxliquid":
                foreach (var emitter in m.GetComponentsInChildren<OriginalParticleEmitter>())
                {
                    var liquid = emitter.Liquid;
                    if (!liquid || (words.Length > 1 && !emitter.name.StartsWith(words[1], StringComparison.OrdinalIgnoreCase))) continue;
                    Debug.Log(FormattableString.Invariant($"MECH FX LIQUID {emitter.name} emits={emitter.Emitting} live={liquid.Count} hanging={liquid.HangingCount} vertices={liquid.VertexCount} tailRatio={liquid.TailRatio:F3}"));
                }
                cmd = null;
                return false;
            case "fxtexture":
                var mapEffects = m.GetComponentInChildren<MapParticleEffects>();
                if (mapEffects)
                    foreach (var animation in mapEffects.AnimatedTextures)
                    {
                        string owners = string.Join(",", animation.Emitters.Where(e => e).Select(e => $"{e.name}:{e.LiveCount}"));
                        Debug.Log($"MECH FX TEXTURE {animation.Texture.name} frame={animation.Frame} pixels={animation.Fingerprint:x8} owners={owners}");
                    }
                cmd = null;
                return false;
            case "fxmotion":
                foreach (var emitter in m.GetComponentsInChildren<OriginalParticleEmitter>())
                {
                    var motion = emitter.Motion;
                    if (motion == null || (words.Length > 1 && !emitter.name.Equals(words[1], StringComparison.OrdinalIgnoreCase))) continue;
                    if (words.Length > 2 && (!emitter.Pawn || !emitter.Pawn.name.Equals(words[2], StringComparison.OrdinalIgnoreCase))) continue;
                    Debug.Log(FormattableString.Invariant($"MECH FX MOTION {emitter.name} live={emitter.LiveCount} accel={motion.Acceleration.ToString("F5")} attraction={motion.Attraction.ToString("F5")} damping={motion.Damping:G} chaos={motion.Chaos:G} delay={motion.ChaosDelay:G}"));
                }
                cmd = null;
                return false;
            case "fxtrajectory":
                foreach (var emitter in m.GetComponentsInChildren<OriginalParticleEmitter>())
                {
                    if (emitter.Motion == null || !emitter.name.Equals(words[1], StringComparison.OrdinalIgnoreCase)) continue;
                    if (words.Length > 2 && (!emitter.Pawn || !emitter.Pawn.name.Equals(words[2], StringComparison.OrdinalIgnoreCase))) continue;
                    var samples = new ParticleSystem.Particle[Mathf.Min(emitter.LiveCount, 14)];
                    int count = emitter.ReadParticles(samples);
                    for (int i = 0; i < count; i++)
                    {
                        var sample = samples[i];
                        Debug.Log(FormattableString.Invariant($"MECH FX PATH {emitter.name} seed={sample.randomSeed} age={sample.startLifetime - sample.remainingLifetime:F5} position={sample.position.ToString("F5")} velocity={sample.velocity.ToString("F5")}"));
                    }
                }
                cmd = null;
                return false;
            case "fxownerprobe":
                var probeMap = m.GetComponentInChildren<MapParticleEffects>();
                var probeEmitter = m.GetComponentsInChildren<OriginalParticleEmitter>()
                    .FirstOrDefault(e => e.name.Equals(words[1], StringComparison.OrdinalIgnoreCase));
                if (probeMap && probeEmitter)
                {
                    const string probeName = "Particle flight probe";
                    var owner = probeEmitter.EmissionOwner;
                    if (!owner || owner.name != probeName)
                    {
                        owner = new GameObject(probeName).transform;
                        owner.SetParent(probeMap.transform, false);
                        owner.SetPositionAndRotation(probeEmitter.transform.position, probeEmitter.transform.rotation);
                        owner.gameObject.AddComponent<Rigidbody>().useGravity = false;
                        probeMap.Attach(words[2], owner, owner);
                    }
                    var driver = owner.GetComponent<Rigidbody>();
                    driver.linearVelocity = new Vector3(float.Parse(words[3]), float.Parse(words[4]), float.Parse(words[5]));
                    Debug.Log($"MECH FX OWNER {probeEmitter.name} actor={probeEmitter.EmissionOwner?.name} velocity={probeEmitter.EmissionOwnerVelocity:F3}");
                }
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
                    gnome.ReportForVerification();
                cmd = null;
                return false;
            case "gnomeview":
                var subject = FindObjectsByType<GnomeAI>(FindObjectsSortMode.None)
                    .FirstOrDefault(gnome => gnome.name.Equals(words[1], StringComparison.OrdinalIgnoreCase));
                if (subject) LookAt(subject.transform.position);
                cmd = null;
                return false;
            case "pixies":
                foreach (var pixie in FindObjectsByType<PixieAI>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    Debug.Log("MECH PIXIE " + pixie.name + " pos=" + pixie.transform.position.ToString("F2") +
                        " dist=" + Vector3.Distance(pixie.transform.position, h.transform.position).ToString("F2"));
                cmd = null;
                return false;
            case "crabs":
                foreach (var volley in m.GetComponentsInChildren<Hp2.Spells.FireCrabVolley>())
                    volley.ReportForVerification();
                foreach (Transform item in m.transform)
                    if (item.name.StartsWith("firecrab", StringComparison.OrdinalIgnoreCase) ||
                        item.name.StartsWith("orangesnail", StringComparison.OrdinalIgnoreCase))
                        Debug.Log("MECH CRAB " + item.name + " pos=" + item.position.ToString("F2") +
                            " dist=" + Vector3.Distance(item.position, h.transform.position).ToString("F2"));
                cmd = null;
                return false;
            case "plants":
                foreach (var plant in m.GetComponentsInChildren<TentaculaMotion>())
                {
                    if (words.Length > 1 && words[1] != plant.name) continue;
                    foreach (var part in plant.GetComponentsInChildren<Hp2.Models.CharacterModel>(true))
                    {
                        var mount = part.transform.parent;
                        var head = part.Bones.FirstOrDefault(b => b.name.Equals("Head", StringComparison.OrdinalIgnoreCase));
                        var upper = part.Bones.FirstOrDefault(b => b.name == "Dummy01");
                        var lower = part.Bones.FirstOrDefault(b => b.name == "Dummy02");
                        float gap = upper && lower ? Vector3.Distance(upper.position, lower.position) : 0;
                        Debug.Log($"PLANT {mount.name} active={part.gameObject.activeInHierarchy} clip={part.PlayingSequence} " +
                            $"anchor={mount.parent.name} root={mount.position:F3} head={head?.position:F3} hp={m.State.Health} gap={gap:F3}");
                    }
                }
                if (words.Length > 2) ScreenCapture.CaptureScreenshot(Path.Combine(shotDir, words[2] + ".png"));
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
            case "lumosfixtures":
                m.GetComponentInChildren<LumosLightFixtures>()?.ReportForVerification(words.Length > 1 ? words[1] : null);
                cmd = null;
                return false;
            case "stage":
                StageFixture(words[1]);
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
            case "stairnpc":
                if (!stairNpc)
                {
                    stairNpc = m.GetComponentsInChildren<Hp2.Models.CharacterModel>()
                        .First(n => n.UsesGroundMotion && n.Renderer.enabled &&
                            n.transform.parent.name.StartsWith("G", StringComparison.OrdinalIgnoreCase) &&
                            n.StandingHeight > .6f);
                    Debug.Log("MECH stair walker " + stairNpc.transform.parent.name);
                    stairNpc.SetNpcGroundMark(new Vector3(-100.23f,43.33f,5.96f), true);
                    stairNpc.PlaySequence("Walk", true);
                }
                return true;
            case "jump":
                moveAxes = new Vector2(float.Parse(words[1]), float.Parse(words[2]));
                jumpStart = h.transform.position;
                jumpApex = jumpStart.y;
                jumpSent = false;
                jumpMounted = false;
                return true;
            case "pos":
                Debug.Log("MECH POS " + h.transform.position.ToString("F3") + " ground=" + body.isGrounded);
                cmd = null;
                return false;
            case "waitmeal":
            case "waitbean":
            case "wait":
            case "stop":
                return true;
            case "release":
                // Hand a scripted session back to the player: stop overriding input
                // and stop touching the movement/spell flags on every frame.
                if (h) h.ReplayInput = false;
                if (sp) sp.ReplayInput = false;
                released = true;
                cmd = null;
                queue.Clear();
                Debug.Log("MECH RELEASE control returned to the player");
                return false;
            default:
                Debug.Log("MECH STATUS pos=" + h.transform.position + " health=" + m.State.Health);
                cmd = null;
                return false;
        }
    }

    private static void Run(string text)
    {
        var words = text.Split(' ');
        if (words[0] == "stairnpc")
        {
            stairNpc.AdvanceNpcOnGround(new Vector3(-98.32f,40.1f,1.59f), 2.5f * Time.deltaTime);
            if (Time.time - since >= float.Parse(words[1])) cmd = null;
            return;
        }
        if (words[0] == "waitmeal" || words[0] == "waitbean")
        {
            if (Time.time - since > 10f)
            {
                Debug.LogError("MECH timeout " + text);
                Application.Quit(1);
                return;
            }
            if (words[0] == "waitmeal")
            {
                var subject = m.GetComponentsInChildren<GnomeAI>().FirstOrDefault(g => g.name == words[1]);
                if (!subject || !subject.GetComponentInChildren<Hp2.Models.CharacterModel>().IsPlayingSequence("eatloop")) return;
                subject.ReportForVerification();
            }
            else
            {
                var bean = m.GetComponentsInChildren<Rigidbody>().FirstOrDefault(b =>
                    b.name == "Jellybean" && Vector3.Distance(b.position, h.transform.position) < 8f);
                if (!bean) return;
                body.enabled = false;
                h.transform.position = bean.position;
                body.enabled = true;
                Debug.Log($"MECH reached loose bean {bean.position:F3}");
            }
            cmd = null;
            return;
        }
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
            // Once the jump turns into a ledge mount, stop holding the approach
            // direction, otherwise the first grounded frame runs the landing
            // check with walk input still applied and starts a new run cycle.
            if (h.IsMounting) jumpMounted = true;
            h.ApplyInput(jumpMounted ? Vector2.zero : moveAxes, !jumpSent, 0f, 0f, delta);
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

    // Test-only staging: find a real BSP standing position with line of sight to a
    // registered target, so a Windows run can cast through the ordinary wand input.
    private static void StageFixture(string name)
    {
        object chosen = null;
        foreach (var target in Targets())
        {
            string targetName = TargetName(target);
            if (targetName != null && targetName.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                chosen = target;
                break;
            }
        }
        if (chosen == null) { Debug.Log("MECH STAGE missing " + name); return; }
        Vector3 center = TargetPosition(chosen);
        var world = m.transform.Find(Path.GetFileNameWithoutExtension(m.MapPath))?.Find("Map geometry")?.GetComponent<MeshCollider>();
        if (!world) { Debug.Log("MECH STAGE no world collider"); return; }
        foreach (float radius in new[] { 1.8f, 2.2f, 2.6f, 3.1f, 3.7f })
        {
            for (int step = 0; step < 24; step++)
            {
                float yaw = step * 15f * Mathf.Deg2Rad;
                var horizontal = new Vector3(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw));
                Vector3 start = center + horizontal * radius + Vector3.up * .5f;
                if (!world.Raycast(new Ray(start, Vector3.down), out var floor, 20f)) continue;
                if (floor.normal.y < .5f) continue; // underside of a ceiling, not a walkable floor
                Vector3 eye = floor.point + Vector3.up * 1.5f;
                Vector3 toTarget = center - eye;
                float distance = toTarget.magnitude;
                if (distance < .6f || distance > 12f) continue;
                if (world.Raycast(new Ray(eye, toTarget / distance), out _, distance - .18f)) continue;
                body.enabled = false;
                h.transform.position = floor.point + Vector3.up * .08f;
                body.enabled = true;
                Physics.SyncTransforms();
                body.Move(Vector3.down * .08f);
                if (!body.isGrounded) continue;
                follow.Snap();
                LookAt(center);
                Debug.Log($"MECH STAGE {name} pos={h.transform.position:F3} floor={floor.point:F3} " +
                    $"center={center:F3} radius={radius:F1} step={step}");
                return;
            }
        }
        Debug.Log("MECH STAGE failed " + name + " center=" + center.ToString("F3"));
    }

    private static IEnumerable<object> Targets()
    {
        if (sp == null) return Enumerable.Empty<object>();
        var list = (IEnumerable)sp.GetType().GetField("targets", bf).GetValue(sp);
        return list.Cast<object>();
    }

    private static string TargetName(object target) => (string)target.GetType().GetField("Name", bf).GetValue(target);
    private static Vector3 TargetPosition(object target) => (Vector3)target.GetType().GetProperty("Position", bf).GetValue(target);

    private IEnumerator Start()
    {
        if (!traceMount) yield break;
        var end = new WaitForEndOfFrame();
        while (true)
        {
            yield return end;
            TraceMount();
        }
    }

    private static void TraceMount()
    {
        if (!traceMount || !h || !body) return;
        if (stairNpc) Debug.Log($"NTRACE actor={stairNpc.transform.parent.position:F3} npc={stairNpc.transform.position:F3}");
        var visual = h.GetComponent<Hp2.Models.PlayableHarryVisual>();
        var model = visual ? visual.Model : null;
        var root = model && model.Bones != null && model.Bones.Length > 0 ? model.Bones[0] : null;
        Debug.Log($"MTRACE f={Time.frameCount} body={h.transform.position:F3} grounded={body.isGrounded} " +
            $"mount={h.IsMounting} model={(model ? model.transform.position : Vector3.zero):F3} " +
            $"root={(root ? root.position : Vector3.zero):F3} motion={visual?.ActiveMotion} " +
            $"feet={(model && model.transform.parent ? model.transform.parent.position : Vector3.zero):F3} " +
            $"eye={(follow ? follow.transform.position : Vector3.zero):F3}");
    }
}
