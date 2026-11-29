using RockyLeague.Core.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace RockyLeague.Car
{
    /// <summary>
    /// Visual trail of a car: two streaks behind the rear wheels when the car goes fast,
    /// and an exhaust flame plus orange streaks while it boosts.
    ///
    /// It only reads the car (speed and boost) and never changes how it drives, so the
    /// physics and the states do not know it exists (SRP). Removing it changes nothing in the game.
    /// </summary>
    [RequireComponent(typeof(CarController))]
    public sealed class CarTrail : MonoBehaviour
    {
        private const int SpriteSize = 32;
        private const float TrailSeconds = 0.35f;
        private const float TrailWidth = 0.22f;
        private const float RearOffset = 0.65f;
        private const float SideOffset = 0.24f;
        private const float ExhaustRate = 120f;
        // A jump bigger than this in one frame is a teleport (kickoff), not driving.
        private const float TeleportDistance = 4f;

        [SerializeField, Tooltip("Transparent particle material; copies are made for the streaks and the exhaust.")]
        private Material _material;
        [SerializeField, Min(0f), Tooltip("Forward speed (m/s) from which the speed streaks appear.")]
        private float _speedForTrail = 12f;
        [SerializeField] private Color _speedColour = new Color(1f, 1f, 1f, 0.45f);
        [SerializeField] private Color _boostColour = new Color(1f, 0.55f, 0.15f, 0.9f);

        private CarController _car;
        private TrailRenderer[] _trails;
        private ParticleSystem _exhaust;
        private Material _trailMaterial;
        private Material _exhaustMaterial;
        private Texture2D _sprite;
        private Vector3 _lastPosition;

        private void Awake()
        {
            _car = GetComponent<CarController>();
            if (_material == null)
            {
                Debug.LogWarning($"{nameof(CarTrail)} on '{name}' has no material, so it shows nothing.", this);
                enabled = false;
                return;
            }

            _trailMaterial = new Material(_material);
            _sprite = ParticleSprites.CreateSoftDot(SpriteSize);
            _exhaustMaterial = new Material(_material);
            _exhaustMaterial.SetTexture("_BaseMap", _sprite);

            _trails = new[]
            {
                CreateTrail("Trail_Left", new Vector3(-SideOffset, 0f, -RearOffset)),
                CreateTrail("Trail_Right", new Vector3(SideOffset, 0f, -RearOffset)),
            };
            _exhaust = CreateExhaust(new Vector3(0f, 0.05f, -RearOffset - 0.05f));
            _lastPosition = transform.position;
        }

        private void LateUpdate()
        {
            bool boosting = _car.IsBoosting;
            bool fast = Mathf.Abs(_car.ForwardSpeed) >= _speedForTrail;
            Color colour = boosting ? _boostColour : _speedColour;
            bool teleported = Vector3.Distance(transform.position, _lastPosition) > TeleportDistance;
            _lastPosition = transform.position;

            foreach (TrailRenderer trail in _trails)
            {
                if (teleported)
                {
                    trail.Clear();
                }

                trail.emitting = boosting || fast;
                trail.startColor = colour;
                trail.endColor = new Color(colour.r, colour.g, colour.b, 0f);
            }

            ParticleSystem.EmissionModule emission = _exhaust.emission;
            emission.rateOverTime = boosting ? ExhaustRate : 0f;
        }

        private void OnDestroy()
        {
            // Made by code, so not freed with the scene.
            Destroy(_trailMaterial);
            Destroy(_exhaustMaterial);
            Destroy(_sprite);
        }

        private TrailRenderer CreateTrail(string trailName, Vector3 localPosition)
        {
            GameObject holder = new GameObject(trailName);
            holder.transform.SetParent(transform, false);
            holder.transform.localPosition = localPosition;

            TrailRenderer trail = holder.AddComponent<TrailRenderer>();
            trail.time = TrailSeconds;
            trail.minVertexDistance = 0.1f;
            trail.widthCurve = AnimationCurve.Linear(0f, TrailWidth, 1f, 0f);
            trail.numCapVertices = 2;
            trail.sharedMaterial = _trailMaterial;
            trail.shadowCastingMode = ShadowCastingMode.Off;
            trail.receiveShadows = false;
            trail.emitting = false;
            return trail;
        }

        /// <summary>A short cone of fire pointing backwards from the rear of the car.</summary>
        private ParticleSystem CreateExhaust(Vector3 localPosition)
        {
            GameObject holder = new GameObject("Boost_Exhaust");
            holder.transform.SetParent(transform, false);
            holder.transform.localPosition = localPosition;
            holder.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);

            ParticleSystem exhaust = holder.AddComponent<ParticleSystem>();
            // A new system starts playing at once; settings like the duration need it stopped.
            exhaust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = exhaust.main;
            main.duration = 1f;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.15f, 0.3f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(3f, 5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.35f, 0.55f);
            main.startColor = new Color(1f, 0.8f, 0.4f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 200;

            ParticleSystem.EmissionModule emission = exhaust.emission;
            emission.rateOverTime = 0f;

            ParticleSystem.ShapeModule shape = exhaust.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 12f;
            shape.radius = 0.08f;

            ParticleSystem.ColorOverLifetimeModule colour = exhaust.colorOverLifetime;
            colour.enabled = true;
            Gradient fade = new Gradient();
            fade.SetKeys(
                new[] { new GradientColorKey(new Color(1f, 0.95f, 0.7f), 0f), new GradientColorKey(new Color(1f, 0.5f, 0.1f), 0.4f), new GradientColorKey(new Color(0.7f, 0.15f, 0.05f), 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.5f), new GradientAlphaKey(0f, 1f) });
            colour.color = fade;

            ParticleSystem.SizeOverLifetimeModule shrink = exhaust.sizeOverLifetime;
            shrink.enabled = true;
            shrink.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.3f));

            ParticleSystemRenderer exhaustRenderer = holder.GetComponent<ParticleSystemRenderer>();
            exhaustRenderer.sharedMaterial = _exhaustMaterial;
            exhaustRenderer.renderMode = ParticleSystemRenderMode.Billboard;

            exhaust.Play();
            return exhaust;
        }
    }
}
