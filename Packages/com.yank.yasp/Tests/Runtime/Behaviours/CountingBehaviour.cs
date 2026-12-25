using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace YanK.Yasp.Tests.Behaviours
{
    // Stands for the scripts that users have in their Animator Controllers, and counts how often Unity runs it. Like those, it is
    // not in an assembly for the editor.
    [NoAutoStaticsCleanup]
    public class CountingBehaviour : StateMachineBehaviour
    {
        // Of all of them together.
        public static int Calls;

        // Also when Unity makes one of its own for playing.
        protected void OnEnable() => Calls++;

        public override void OnStateEnter(Animator animator, AnimatorStateInfo state, int layer) => Calls++;

        public override void OnStateUpdate(Animator animator, AnimatorStateInfo state, int layer) => Calls++;

        public override void OnStateExit(Animator animator, AnimatorStateInfo state, int layer) => Calls++;

        public override void OnStateMachineEnter(Animator animator, int path) => Calls++;

        public override void OnStateMachineExit(Animator animator, int path) => Calls++;
    }
}
