using UnityEngine;

namespace ARPets
{
    public enum DogState { Idle, LieDown, Sleep, Wake, Follow, ChaseBall, BringBall }

    [System.Serializable]
    public sealed class DogBreed
    {
        public string label;
        public GameObject[] coats;
        public string[] coatNames;
        public RuntimeAnimatorController controller;
        public float shoulderHeight;
        public string mouthBone;
        public Vector3 mouthOffset;
        public float lieSeconds;
        public float wakeSeconds;
    }

    public sealed class DogActor : MonoBehaviour
    {
        public const float WakeRadius = 1.6f;
        public const float FollowRadius = 3.3f;
        private const float StopRadius = 0.85f;
        private const float RestDelay = 7f;
        private static readonly int Idle = Animator.StringToHash("Base Layer.Idle");
        private static readonly int LieDown = Animator.StringToHash("Base Layer.LieDown");
        private static readonly int Sleep = Animator.StringToHash("Base Layer.Sleep");
        private static readonly int Wake = Animator.StringToHash("Base Layer.Wake");
        private static readonly int Walk = Animator.StringToHash("Base Layer.Walk");
        private static readonly int Run = Animator.StringToHash("Base Layer.Run");

        private Animator animator;
        private Transform mouth;
        private Transform model;
        private Transform ball;
        private DogBreed breed;
        private Vector3 ballStart;
        private Vector3 ballTarget;
        private Vector3 bed;
        private float settled;
        private float stateTime;
        private float flightTime;
        private bool hasBall;
        private bool pendingFetch;

        public DogState State { get; private set; }
        public bool IsFetching => pendingFetch || State is DogState.ChaseBall or DogState.BringBall;
        public bool HoldingBall => hasBall;

        public void SetAppearance(DogBreed choice, int coat)
        {
            CancelFetch();
            if (model) Destroy(model.gameObject);
            breed = choice;
            model = Instantiate(choice.coats[coat], transform, false).transform;
            animator = model.GetComponentInChildren<Animator>();
            animator.runtimeAnimatorController = choice.controller;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            mouth = null;
            foreach (Transform bone in animator.GetComponentsInChildren<Transform>(true))
                if (bone.name == breed.mouthBone) { mouth = bone; break; }
            bed = transform.position;
            settled = 0f;
            Enter(DogState.Idle, true);
        }

        public void Fetch(Transform toy, Vector3 landing)
        {
            if (IsFetching) return;
            ball = toy;
            ballStart = toy.position;
            ballTarget = landing;
            ball.gameObject.SetActive(true);
            flightTime = 0f;
            pendingFetch = State is DogState.Sleep or DogState.LieDown or DogState.Wake;
            if (pendingFetch)
            {
                if (State != DogState.Wake) Enter(DogState.Wake);
            }
            else Enter(DogState.ChaseBall);
        }

        public void ForceRest()
        {
            CancelFetch();
            Enter(DogState.LieDown, true);
        }

        public void CancelFetch()
        {
            if (ball) ball.gameObject.SetActive(false);
            ball = null;
            hasBall = false;
            pendingFetch = false;
        }

        public void Tick(float dt, Vector3 viewer, bool follow)
        {
            stateTime += dt;
            var viewerDistance = FlatDistance(viewer, transform.position);
            if (ball && IsFetching && !hasBall)
            {
                flightTime += dt;
                float t = Mathf.Clamp01(flightTime / 0.65f);
                ball.position = Vector3.Lerp(ballStart, ballTarget, t) + Vector3.up * (0.5f * Mathf.Sin(t * Mathf.PI));
            }

            switch (State)
            {
                case DogState.Idle:
                    if (follow && viewerDistance > StopRadius + .2f && viewerDistance <= WakeRadius)
                        Enter(DogState.Follow);
                    else if (viewerDistance >= WakeRadius || !follow)
                    {
                        settled += dt;
                        if (settled >= RestDelay) Enter(DogState.LieDown);
                    }
                    else settled = 0f;
                    break;
                case DogState.LieDown:
                    if (stateTime >= breed.lieSeconds) Enter(DogState.Sleep);
                    break;
                case DogState.Sleep:
                    if (follow && viewerDistance <= WakeRadius) Enter(DogState.Wake);
                    break;
                case DogState.Wake:
                    if (stateTime >= breed.wakeSeconds)
                    {
                        if (pendingFetch)
                        {
                            pendingFetch = false;
                            Enter(DogState.ChaseBall);
                        }
                        else Enter(DogState.Follow);
                    }
                    break;
                case DogState.Follow:
                    if (!follow || viewerDistance > FollowRadius + .5f || Move(viewer, .8f, StopRadius, dt))
                        Enter(DogState.Idle);
                    break;
                case DogState.ChaseBall:
                    if (Move(ballTarget, 2.4f, .22f, dt) && flightTime >= .65f)
                    {
                        hasBall = true;
                        Enter(DogState.BringBall);
                    }
                    break;
                case DogState.BringBall:
                    var recipient = FlatDistance(viewer, bed) <= 4f ? viewer : bed;
                    if (Move(recipient, 1.5f, .75f, dt))
                    {
                        hasBall = false;
                        Vector3 drop = transform.position + transform.forward * .43f;
                        ball.position = new Vector3(drop.x, ballTarget.y, drop.z);
                        ball = null;
                        Enter(DogState.Idle);
                    }
                    break;
            }
        }

        public void UpdateHeldBall()
        {
            if (hasBall && ball)
                ball.position = mouth ? mouth.TransformPoint(breed.mouthOffset) :
                    transform.position + transform.forward * (breed.shoulderHeight * .79f) + Vector3.up * (breed.shoulderHeight * .89f);
        }

        private void Enter(DogState next, bool force = false)
        {
            if (next == State && !force) return;
            Debug.Log($"[ARPets] Chien : {State} → {next}");
            State = next;
            stateTime = 0f;
            settled = 0f;
            int clip = next switch
            {
                DogState.LieDown => LieDown,
                DogState.Sleep => Sleep,
                DogState.Wake => Wake,
                DogState.Follow => Walk,
                DogState.ChaseBall or DogState.BringBall => Run,
                _ => Idle
            };
            if (force) animator.Play(clip, 0, 0);
            else animator.CrossFadeInFixedTime(clip, .14f, 0);
        }

        private bool Move(Vector3 target, float speed, float stop, float dt)
        {
            Vector3 offset = target - transform.position;
            offset.y = 0f;
            float distance = offset.magnitude;
            if (distance <= stop + .015f) return true;
            Vector3 heading = offset / distance;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(heading), dt * 540f);
            if (Vector3.Dot(transform.forward, heading) > .35f)
                transform.position += heading * Mathf.Min(distance - stop, speed * dt);
            return false;
        }

        private static float FlatDistance(Vector3 a, Vector3 b)
        {
            a.y = b.y;
            return Vector3.Distance(a, b);
        }
    }
}
