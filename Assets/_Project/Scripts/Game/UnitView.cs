using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace VampireSpawn.Game
{
    public sealed class UnitView : MonoBehaviour
    {
        public int Id { get; private set; }
        public float HpFraction { get; private set; } = 1f;
        // The vampire's hp bars still to empty as playback shows them (docs/systems/boss-gimmicks.md 1-1).
        public int BarsLeft { get; set; }
        public bool Lying { get; private set; }
        // A guard lying in its corpse pose; unlike a corpse it keeps its ring and hp (docs/art/unit-visuals.md 4-2).
        public bool Feigning { get; private set; }
        public float Height => art.unitHeight * art.hexSize * (look != null && look.scale > 0f ? look.scale : 1f);
        public UnitSounds Sounds { get; set; }

        static readonly int WalkParam = Animator.StringToHash("Walk"), RiseState = Animator.StringToHash("Rise"), RiseTime = Animator.StringToHash("RiseTime"), IdleState = Animator.StringToHash("Idle"),
            AttackState = Animator.StringToHash("Attack"), AttackSpeed = Animator.StringToHash("AttackSpeed");
        // The Any State → Death blend in Unit.controller; rising blends back to Idle as fast.
        const float Blend = 0.05f;
        // docs/art/unit-visuals.md 2-2: how long the weapon sticks at the blow at 1x, the share of the wind-up spent blending into it, and the blend to rest out of a cut swing.
        const float StickSeconds = 0.06f, SwingBlend = 0.25f, RestBlend = 0.3f;

        Animator animator;
        UnitMotion motion;
        Transform model;
        GameObject coffin, ring;
        Mesh ringMesh;
        ArtCatalog art;
        UnitLook look;
        bool armed;
        float yaw;

        // armed: false for spawns and corpses, which lost their weapons (docs/art/unit-visuals.md 1).
        // inCoffin: a sleeping vampire is only its coffin until it wakes (docs/art/unit-visuals.md 5).
        public static UnitView Create(ArtCatalog art, UnitLook look, Transform parent, int id, Vector3 at, float yaw, bool armed, bool inCoffin = false)
        {
            var root = new GameObject("Unit " + id);
            root.transform.SetParent(parent, false);
            root.transform.position = at;
            var view = root.AddComponent<UnitView>();
            view.Id = id;
            view.art = art;
            view.look = look;
            view.armed = armed;
            view.yaw = yaw;

            if (inCoffin)
            {
                view.Lying = true;
                view.coffin = Coffin(art, root.transform);
            }
            else view.BuildModel();
            return view;
        }

        void BuildModel()
        {
            var prefab = look.Model;
            model = Instantiate(prefab, transform).transform;
            model.name = prefab.name;
            model.localPosition = Vector3.zero;
            model.localRotation = Quaternion.Euler(0f, yaw, 0f);
            FitHeight(model, Height);
            if (look.bareBack) BareBack(model);
            if (armed) Arm(model, look);
            animator = model.GetComponentInChildren<Animator>();
            if (animator == null) return;
            animator.runtimeAnimatorController = !armed && look.rig == Rig.Sidekick && art.spawnAnimator != null ? Unarmed(art, look)
                : look.animator != null ? look.animator : art.unitAnimator;
            animator.applyRootMotion = true;
            if (animator.runtimeAnimatorController != null) LearnSwing();
            motion = animator.gameObject.AddComponent<UnitMotion>();
            motion.model = model;
        }

        // A Sidekick preset is one mesh: its back ornament goes by skinning those bones to a point without size (docs/art/unit-visuals.md 3).
        static void BareBack(Transform model)
        {
            var back = System.Array.Find(model.GetComponentsInChildren<Transform>(true), b => b.name == "backAttach");
            if (back == null) return;
            var none = new GameObject("Bare Back").transform;
            none.SetParent(back.parent, false);
            none.localScale = Vector3.zero;
            foreach (var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                skin.bones = System.Array.ConvertAll(skin.bones, b => b != null && b.IsChildOf(back) ? none : b);
        }

        static void Arm(Transform model, UnitLook look)
        {
            if (look.weapons == null) return;
            var bones = model.GetComponentsInChildren<Transform>(true);
            foreach (var g in look.weapons)
            {
                if (g.prefab == null) continue;
                var name = UnitLook.Bone(look.rig, g.hand);
                var bone = System.Array.Find(bones, b => b.name == name);
                if (bone == null) { Debug.LogWarning(look.name + ": 뼈 " + name + " 이 없어 " + g.prefab.name + " 를 붙이지 못했다"); continue; }
                var w = Instantiate(g.prefab, bone, false).transform;
                var rotation = UnitLook.Socket(look.rig, g.hand, g.hold) * Quaternion.Euler(g.rotation);
                w.localRotation = rotation;
                w.localPosition = Palm(look.rig, bone) + g.position - rotation * GripPoint(w, g.hold);
                foreach (var c in w.GetComponentsInChildren<Collider>(true)) BoardView.Kill(c);
            }
        }

        // Polygon Hand_L/Hand_R sit at the wrist joint, so a weapon on the bone origin is held by the wrist; Sidekick prop bones already sit in the palm.
        public const float PalmShare = 0.6f;

        public static Vector3 Palm(Rig rig, Transform hand)
        {
            if (rig != Rig.Polygon) return Vector3.zero;
            foreach (Transform c in hand) if (c.name.StartsWith("Finger_01")) return c.localPosition * PalmShare;
            return Vector3.zero;
        }

        // Where the hand closes, in the weapon's own space: its pivot, or a share up the shaft for poles and spears.
        static Vector3 GripPoint(Transform weapon, Hold hold)
        {
            if (hold != Hold.Pole && hold != Hold.Spear) return Vector3.zero;
            float min = float.MaxValue, max = float.MinValue;
            foreach (var mf in weapon.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                var b = mf.sharedMesh.bounds;
                for (var i = 0; i < 8; i++)
                {
                    var corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var y = weapon.InverseTransformPoint(mf.transform.TransformPoint(corner)).y;
                    min = Mathf.Min(min, y);
                    max = Mathf.Max(max, y);
                }
            }
            return min > max ? Vector3.zero : Vector3.up * Mathf.Lerp(min, max, hold == Hold.Spear ? UnitLook.SpearGrip : UnitLook.PoleGrip);
        }

        static GameObject Coffin(ArtCatalog art, Transform parent)
        {
            var c = Instantiate(art.coffin, parent, false);
            c.name = "Coffin";
            foreach (var col in c.GetComponentsInChildren<Collider>(true)) BoardView.Kill(col);
            if (!BoardView.Drawn(c.transform, out var b)) return c;
            if (b.size.x > b.size.z) c.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            var length = Mathf.Max(b.size.x, b.size.z);
            if (length > 0.01f) c.transform.localScale *= art.unitHeight * art.hexSize / length;
            return c;
        }

        // docs/art/ui-style.md 8-1 8: a side-coloured ring on the ground under a standing unit.
        public const float RingOuter = 0.42f, RingInner = 0.3f, RingAlpha = 0.8f, RingLift = 0.05f;

        public void Ring(Color side)
        {
            if (art.overlay == null) return;
            const int sides = 40;
            var verts = new Vector3[sides * 2];
            var colors = new Color[sides * 2];
            var tris = new int[sides * 6];
            var c = Screens.Ui.Alpha(side, RingAlpha).linear;
            for (var i = 0; i < sides; i++)
            {
                var a = i * Mathf.PI * 2f / sides;
                var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * art.hexSize;
                verts[i * 2] = d * RingInner + Vector3.up * RingLift;
                verts[i * 2 + 1] = d * RingOuter + Vector3.up * RingLift;
                colors[i * 2] = colors[i * 2 + 1] = c;
                int k = i * 2, n = (i + 1) % sides * 2;
                System.Array.Copy(new[] { k, n, k + 1, k + 1, n, n + 1 }, 0, tris, i * 6, 6);
            }
            ringMesh = new Mesh { name = "Unit Ring", vertices = verts, colors = colors, triangles = tris };
            ring = new GameObject("Ring");
            ring.transform.SetParent(transform, false);
            ring.AddComponent<MeshFilter>().sharedMesh = ringMesh;
            var mr = ring.AddComponent<MeshRenderer>();
            mr.sharedMaterial = art.overlay;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ring.SetActive(!Lying);
        }

        // Each ring carries its side's vertex colour, so the mesh is the unit's own.
        void OnDestroy()
        {
            if (ringMesh == null) return;
            if (Application.isPlaying) Destroy(ringMesh); else DestroyImmediate(ringMesh);
        }

        static void FitHeight(Transform t, float height)
        {
            if (BoardView.Drawn(t, out var b) && b.size.y > 0.01f) t.localScale *= height / b.size.y;
        }

        public void SetHp(int hp, int max)
        {
            HpFraction = max > 0 ? Mathf.Clamp01((float)hp / max) : 0f;
        }

        public void SetWalking(bool walking)
        {
            if (motion != null) motion.walking = walking;
            if (animator != null && animator.runtimeAnimatorController != null) animator.SetBool(WalkParam, walking);
        }

        public void Trigger(string name)
        {
            if (animator != null && animator.runtimeAnimatorController != null) animator.SetTrigger(name);
        }

        // docs/art/unit-visuals.md 2-2, 30 fps: when the blow lands in each attack clip, when its swing is cut because the clip goes on to raise the weapon for another blow (0: never), and the wind-up it is given (before pace). A clip not listed is a bow draw, loosed on its last frame.
        static readonly (string clip, float lands, float cut, float windUp)[] Blows =
        {
            ("LightCombo01A", 12f / 30f, 0f, 0.2f),
            ("HeavyCombo01A", 33f / 30f, 39f / 30f, 0.3f),
            ("HeavyStab01", 30f / 30f, 0f, 0.3f),
        };

        AnimationClip swing;
        float lands, cut;
        Coroutine attacking;

        public float WindUp { get; private set; }
        // Where in the Attack state (0..1) the blow lands.
        public float BlowAt => swing != null ? lands / swing.length : 0f;

        void LearnSwing()
        {
            swing = System.Array.Find(animator.runtimeAnimatorController.animationClips, IsSwing);
            if (swing == null) return;
            var blow = System.Array.Find(Blows, b => swing.name.Contains(b.clip));
            (lands, cut, WindUp) = blow.clip != null ? (blow.lands, blow.cut, blow.windUp) : (swing.length, 0f, 0.3f);
        }

        static bool IsSwing(AnimationClip c) => c != null && !c.name.Contains("ReturnToIdle") && (c.name.Contains("Attack_") || c.name.Contains("ToDrawn"));

        // The clip runs at whatever speed lands the blow windUp seconds from now, then recovers at the playback speed.
        public void Attack(float windUp, float speed)
        {
            if (swing == null) return;
            if (attacking != null) StopCoroutine(attacking);
            attacking = StartCoroutine(Attacking(windUp, speed));
        }

        IEnumerator Attacking(float windUp, float speed)
        {
            animator.SetFloat(AttackSpeed, windUp > 0f ? lands / windUp : 1f);
            // Not a trigger: one set while still in Attack would wait and swing late.
            animator.CrossFadeInFixedTime(AttackState, windUp * SwingBlend, 0, 0f);
            if (windUp > 0f) yield return new WaitForSeconds(windUp);
            // A bow looses here instead of sticking.
            if (windUp > 0f && BlowAt < 1f)
            {
                // Whole frames run past the blow, most at high playback speeds.
                animator.Play(AttackState, 0, BlowAt);
                animator.SetFloat(AttackSpeed, 0f);
                yield return new WaitForSeconds(StickSeconds / speed);
            }
            var pace = Mathf.Max(1f, speed);
            animator.SetFloat(AttackSpeed, pace);
            if (cut > 0f)
            {
                yield return new WaitForSeconds((windUp > 0f ? cut - lands : cut) / pace);
                // A hit, a fall or a walk may have ended the swing already.
                if (!animator.IsInTransition(0) && animator.GetCurrentAnimatorStateInfo(0).shortNameHash == AttackState) animator.CrossFadeInFixedTime(IdleState, RestBlend / pace);
            }
            attacking = null;
        }

        float fall = 1f;

        // At high playback speeds the fall keeps up with what follows it, or the spawn stands up before its body is down.
        public void Fall(float speed)
        {
            fall = Mathf.Max(1f, speed);
            if (animator != null) animator.speed = fall;
            if (!Feigning) Trigger("Death");
        }

        // Moves the unit but leaves its body where it stands; the step in the next swing brings it along.
        public void StepTo(Vector3 spot)
        {
            var body = model != null ? model.position : spot;
            transform.position = spot;
            if (model != null) model.position = body;
        }

        public void Face(Vector3 worldTarget)
        {
            if (model == null) return;
            if (turning != null) { StopCoroutine(turning); turning = null; }
            var d = worldTarget - transform.position;
            d.y = 0f;
            if (d.sqrMagnitude > 0.0001f) model.rotation = Quaternion.LookRotation(d);
        }

        // docs/art/unit-visuals.md 4: the vampire turns toward the ally it watches over seconds (ui-style.md 8-9 1).
        public void TurnTo(Vector3 worldTarget, float seconds)
        {
            if (model == null) return;
            var d = worldTarget - transform.position;
            d.y = 0f;
            if (d.sqrMagnitude <= 0.0001f) return;
            if (turning != null) StopCoroutine(turning);
            turning = StartCoroutine(Turn(Quaternion.LookRotation(d), seconds));
        }

        Coroutine turning;

        System.Collections.IEnumerator Turn(Quaternion to, float seconds)
        {
            var from = model.rotation;
            for (var t = 0f; t < 1f; t += Time.unscaledDeltaTime / seconds)
            {
                model.rotation = Quaternion.Slerp(from, to, t);
                yield return null;
            }
            model.rotation = to;
            turning = null;
        }

        GroundFx.Sigil sigil;

        // docs/art/ui-style.md 8-9 2: the full-moon prey's brand under its feet.
        public void Brand(bool sear)
        {
            if (sigil == null) sigil = GroundFx.Sigil.Create(transform, art.hexSize);
            sigil.Show(sear);
        }

        public void Unbrand(float seconds)
        {
            if (sigil != null) sigil.Hide(seconds);
        }

        // docs/art/unit-visuals.md 4-1: Rise plays the death clip at RiseTime (0..1); a corpse holds 1, rising runs it down to 0.
        public void LieDown()
        {
            Lying = true;
            if (ring != null) ring.SetActive(false);
            HoldDeathPose();
        }

        public void FeignDeath()
        {
            Feigning = true;
            HoldDeathPose();
        }

        void HoldDeathPose()
        {
            if (animator == null) return;
            animator.Play(RiseState, 0, 0f);
            animator.SetFloat(RiseTime, 1f);
        }

        public void TakePose(UnitView from)
        {
            if (model == null || from == null || from.model == null) return;
            model.localPosition = from.model.localPosition;
            model.localRotation = from.model.localRotation;
        }

        public void Rise(float seconds)
        {
            Feigning = false;
            if (animator == null) return;
            if (seconds > 0f) StartCoroutine(Rising(seconds));
            else animator.Play(IdleState, 0, 0f);
        }

        IEnumerator Rising(float seconds)
        {
            var from = model.localRotation;
            var to = Quaternion.Euler(0f, yaw, 0f);
            animator.Play(RiseState, 0, 0f);
            for (var t = 0f; t < seconds; t += Time.deltaTime)
            {
                animator.SetFloat(RiseTime, 1f - t / seconds);
                model.localRotation = Quaternion.Slerp(from, to, t / seconds);
                yield return null;
            }
            animator.SetFloat(RiseTime, 0f);
            model.localRotation = to;
            animator.CrossFade(IdleState, Blend);
        }

        public float DeathSeconds
        {
            get
            {
                var clip = animator != null ? DeathClip(animator.runtimeAnimatorController) : null;
                return clip != null ? (clip.length + Blend) / fall : 0f;
            }
        }

        static AnimationClip DeathClip(RuntimeAnimatorController c) => c == null ? null : System.Array.Find(c.animationClips, IsDeath);

        static bool IsDeath(AnimationClip c) => c != null && c.name.Contains("Death");

        static readonly Dictionary<UnitLook, RuntimeAnimatorController> unarmed = new Dictionary<UnitLook, RuntimeAnimatorController>();

        // docs/art/unit-visuals.md 4-1 4: an unarmed corpse or spawn falls and rises with the death clip of its armed look.
        static RuntimeAnimatorController Unarmed(ArtCatalog art, UnitLook look)
        {
            var death = DeathClip(look.animator);
            if (death == null || death == DeathClip(art.spawnAnimator) || !(art.spawnAnimator is AnimatorOverrideController spawn)) return art.spawnAnimator;
            if (unarmed.TryGetValue(look, out var made) && made != null) return made;
            var clips = new List<KeyValuePair<AnimationClip, AnimationClip>>();
            spawn.GetOverrides(clips);
            for (var i = 0; i < clips.Count; i++)
                if (IsDeath(clips[i].Key)) clips[i] = new KeyValuePair<AnimationClip, AnimationClip>(clips[i].Key, death);
            var o = new AnimatorOverrideController(spawn.runtimeAnimatorController) { name = spawn.name + " " + death.name };
            o.ApplyOverrides(clips);
            return unarmed[look] = o;
        }

        public void StandUp()
        {
            Lying = false;
            if (ring != null) ring.SetActive(true);
            if (coffin != null) { BoardView.Kill(coffin); coffin = null; }
            if (model == null) { BuildModel(); return; }
            model.localRotation = Quaternion.Euler(0f, model.localEulerAngles.y, 0f);
            model.localPosition = Vector3.zero;
            if (animator != null) animator.enabled = true;
        }
    }
}
