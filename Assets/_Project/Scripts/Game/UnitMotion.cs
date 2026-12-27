using UnityEngine;

namespace VampireSpawn.Game
{
    // docs/art/unit-visuals.md 2-1: the clip's root motion moves the model, the unit root stays on its hex.
    [RequireComponent(typeof(Animator))]
    public sealed class UnitMotion : MonoBehaviour
    {
        static readonly int IdleState = Animator.StringToHash("Idle"), RecoverState = Animator.StringToHash("Recover");
        // SmoothDamp times: about 0.5 s back to the hex after a blow, 0.25 s when walking off.
        const float Settle = 0.16f, WalkSettle = 0.08f;
        // The next hex is 1.73 away: any further out and the body stands inside its target.
        const float Lunge = 0.7f;

        public Transform model;
        public bool walking;

        Animator animator;
        Vector3 velocity;

        void Awake() => animator = GetComponent<Animator>();

        void OnAnimatorMove()
        {
            if (animator == null || model == null) return;
            var state = (animator.IsInTransition(0) ? animator.GetNextAnimatorStateInfo(0) : animator.GetCurrentAnimatorStateInfo(0)).shortNameHash;
            if (!walking && state != IdleState && state != RecoverState)
            {
                var d = animator.deltaPosition;
                d.y = 0f;
                model.position += d;
                model.localPosition = Vector3.ClampMagnitude(model.localPosition, Lunge);
                return;
            }
            model.localPosition = Vector3.SmoothDamp(model.localPosition, Vector3.zero, ref velocity, walking ? WalkSettle : Settle);
        }
    }
}
