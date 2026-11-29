using RockyLeague.Arena;
using UnityEngine;

namespace RockyLeague.Environment
{
    /// <summary>
    /// Slow motion right after a goal, as in Rocket League: time drops to a fraction of its
    /// speed while the explosion throws the cars back, then smoothly returns to normal.
    ///
    /// Another subscriber of the referee's GoalScored event (Observer). It respects the
    /// pause menu, which also uses <c>Time.timeScale</c>: if someone pauses during the slow
    /// motion, this class lets go and the pause menu decides the time from then on.
    /// The physics step is scaled with the time, so the slow motion stays smooth.
    /// </summary>
    public sealed class GoalSlowMotion : MonoBehaviour
    {
        private const float SlowScale = 0.25f;
        // Real seconds at full slow motion, then real seconds to get back to normal speed.
        private const float HoldSeconds = 0.8f;
        private const float RecoverSeconds = 0.6f;

        private IGoalSource _goals;
        private float _normalFixedDeltaTime;
        private float _elapsed;
        private bool _active;

        public void Initialize(IGoalSource goals)
        {
            _goals = goals;
        }

        private void Start()
        {
            if (_goals == null)
            {
                enabled = false;
                return;
            }

            _normalFixedDeltaTime = Time.fixedDeltaTime;
            _goals.GoalScored += OnGoalScored;
        }

        private void OnDestroy()
        {
            if (_goals != null)
            {
                _goals.GoalScored -= OnGoalScored;
            }

            if (_active)
            {
                Finish(true);
            }
        }

        private void OnGoalScored(object sender, GoalScoredEventArgs e)
        {
            // Only start from normal speed: never override a pause.
            if (!Mathf.Approximately(Time.timeScale, 1f))
            {
                return;
            }

            _elapsed = 0f;
            _active = true;
            SetScale(SlowScale);
        }

        private void Update()
        {
            if (!_active)
            {
                return;
            }

            // Someone else (the pause menu) changed the time: let go without touching it.
            if (Mathf.Approximately(Time.timeScale, 0f))
            {
                Finish(false);
                return;
            }

            // Real time, because the game time is the thing being slowed down.
            _elapsed += Time.unscaledDeltaTime;
            if (_elapsed >= HoldSeconds + RecoverSeconds)
            {
                Finish(true);
                return;
            }

            float recover = Mathf.Clamp01((_elapsed - HoldSeconds) / RecoverSeconds);
            SetScale(Mathf.Lerp(SlowScale, 1f, Mathf.SmoothStep(0f, 1f, recover)));
        }

        private void SetScale(float scale)
        {
            Time.timeScale = scale;
            Time.fixedDeltaTime = _normalFixedDeltaTime * scale;
        }

        private void Finish(bool restoreTime)
        {
            _active = false;
            Time.fixedDeltaTime = _normalFixedDeltaTime;
            if (restoreTime)
            {
                Time.timeScale = 1f;
            }
        }
    }
}
