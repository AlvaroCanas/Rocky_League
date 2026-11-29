using System.Collections.Generic;
using RockyLeague.Arena;
using RockyLeague.Core.Rendering;
using UnityEngine;

namespace RockyLeague.Environment
{
    /// <summary>
    /// What happens in the stadium when a goal counts: the ball explodes inside the goal
    /// with a flash and a shockwave that pushes the nearby cars away, and fireworks in the
    /// scoring team's colour go up from the roof of the stands.
    ///
    /// Another subscriber of the referee's GoalScored event (Observer): the referee does
    /// not know it exists, and removing it changes nothing in the rules of the match.
    /// All the particles are set up by code.
    /// </summary>
    public sealed class GoalCelebrationEffects : MonoBehaviour
    {
        private const int SpriteSize = 64;
        private const int ExplosionParticles = 260;
        private const float ShockwaveRadius = 40f;
        private const float ShockwaveSpeed = 32f;
        private const float ShockwaveLift = 2.5f;
        private const float ShockwaveSpin = 6f;
        private const float FlashSeconds = 0.6f;
        private const float FlashIntensity = 12f;
        private const int RocketsPerGoal = 16;
        private const float SecondsBetweenRockets = 0.18f;

        private readonly List<Vector3> _launchSpots = new List<Vector3>();
        private readonly Collider[] _hits = new Collider[64];
        private IGoalSource _goals;
        private ArenaBuilder _arena;
        private EnvironmentColours _colours;
        private Material _material;
        private Texture2D _sprite;
        private ParticleSystem _explosion;
        private ParticleSystem _rockets;
        private Light _flash;
        private float _flashTimeLeft;
        private int _rocketsLeft;
        private float _nextRocketIn;
        private Color _rocketColour;

        /// <param name="particleMaterial">Transparent particle material; a copy gets the round sprite.</param>
        public void Initialize(IGoalSource goals, ArenaBuilder arena, Material particleMaterial, StadiumLayout layout, EnvironmentColours colours)
        {
            _goals = goals;
            _arena = arena;
            _colours = colours;
            _sprite = ParticleSprites.CreateSoftDot(SpriteSize);
            _material = new Material(particleMaterial);
            _material.SetTexture("_BaseMap", _sprite);

            _explosion = CreateExplosion();
            _rockets = CreateRockets();
            _flash = CreateFlash();

            // Rockets leave from the roof of the four stands: the corners and the middle of each side.
            Vector2 outer = layout.OuterHalfSize;
            float roof = layout.BackWallHeight + 1f;
            foreach (float x in new[] { -outer.x, 0f, outer.x })
            {
                foreach (float z in new[] { -outer.y, 0f, outer.y })
                {
                    if (x != 0f || z != 0f)
                    {
                        _launchSpots.Add(new Vector3(x, roof, z));
                    }
                }
            }
        }

        private void Start()
        {
            if (_goals == null || _arena == null)
            {
                enabled = false;
                return;
            }

            _goals.GoalScored += OnGoalScored;
        }

        private void OnDestroy()
        {
            if (_goals != null)
            {
                _goals.GoalScored -= OnGoalScored;
            }

            // Made by code, so not freed with the scene.
            Destroy(_material);
            Destroy(_sprite);
        }

        private void OnGoalScored(object sender, GoalScoredEventArgs e)
        {
            Color colour = _colours.SeatColour(e.ScoringTeam);
            Vector3 goalCentre = _arena.GetGoalCenter(e.ConcedingTeam);

            Explode(goalCentre, colour);
            PushAway(goalCentre);

            _rocketColour = colour;
            _rocketsLeft = RocketsPerGoal;
            _nextRocketIn = 0.3f;
        }

        private void Update()
        {
            if (_flashTimeLeft > 0f)
            {
                _flashTimeLeft -= Time.deltaTime;
                _flash.intensity = FlashIntensity * Mathf.Clamp01(_flashTimeLeft / FlashSeconds);
                _flash.enabled = _flashTimeLeft > 0f;
            }

            if (_rocketsLeft <= 0)
            {
                return;
            }

            _nextRocketIn -= Time.deltaTime;
            if (_nextRocketIn <= 0f)
            {
                LaunchRocket();
                _rocketsLeft--;
                _nextRocketIn = SecondsBetweenRockets;
            }
        }

        private void Explode(Vector3 centre, Color colour)
        {
            ParticleSystem.EmitParams burst = new ParticleSystem.EmitParams();
            burst.position = centre;
            burst.applyShapeToPosition = true;
            burst.startColor = Color.Lerp(colour, Color.white, 0.25f);
            _explosion.Emit(burst, ExplosionParticles);

            _flash.transform.position = centre;
            _flash.color = colour;
            _flash.intensity = FlashIntensity;
            _flash.enabled = true;
            _flashTimeLeft = FlashSeconds;
        }

        /// <summary>Every body near the goal (cars and ball) gets thrown back and up, spinning.</summary>
        private void PushAway(Vector3 centre)
        {
            int count = Physics.OverlapSphereNonAlloc(centre, ShockwaveRadius, _hits, ~0, QueryTriggerInteraction.Ignore);
            HashSet<Rigidbody> pushed = new HashSet<Rigidbody>();
            for (int i = 0; i < count; i++)
            {
                Rigidbody body = _hits[i].attachedRigidbody;
                if (body == null || body.isKinematic || !pushed.Add(body))
                {
                    continue;
                }

                body.AddExplosionForce(ShockwaveSpeed, centre, ShockwaveRadius, ShockwaveLift, ForceMode.VelocityChange);
                // A random spin so the cars tumble through the air, as in Rocket League.
                body.AddTorque(Random.onUnitSphere * ShockwaveSpin, ForceMode.VelocityChange);
            }
        }

        private void LaunchRocket()
        {
            Vector3 spot = _launchSpots[Random.Range(0, _launchSpots.Count)];
            // Lean the rocket a little towards the field so it bursts over the stands.
            Vector3 inward = new Vector3(-spot.x, 0f, -spot.z).normalized * Random.Range(2f, 6f);

            ParticleSystem.EmitParams rocket = new ParticleSystem.EmitParams();
            rocket.position = spot;
            rocket.velocity = Vector3.up * Random.Range(30f, 40f) + inward;
            // Every third rocket is gold, the rest in the team colour.
            rocket.startColor = _rocketsLeft % 3 == 0 ? new Color(1f, 0.85f, 0.4f) : _rocketColour;
            _rockets.Emit(rocket, 1);
        }

        /// <summary>A sphere of sparks that slow down and fade.</summary>
        private ParticleSystem CreateExplosion()
        {
            ParticleSystem system = CreateSystem("Goal_Explosion", transform);
            ParticleSystem.MainModule main = system.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(14f, 34f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.7f, 1.8f);
            main.gravityModifier = 0.25f;
            main.maxParticles = 1000;

            ParticleSystem.ShapeModule shape = system.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 1f;

            ParticleSystem.LimitVelocityOverLifetimeModule drag = system.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.limit = 4f;
            drag.dampen = 0.08f;

            AddFade(system, 0.15f);
            return system;
        }

        /// <summary>
        /// Rockets with a spark trail that burst into a ball of sparks when they die.
        /// The trail and the burst are sub-emitters that take the rocket's colour.
        /// </summary>
        private ParticleSystem CreateRockets()
        {
            ParticleSystem rockets = CreateSystem("Firework_Rockets", transform);
            ParticleSystem.MainModule main = rockets.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.1f, 1.4f);
            main.startSpeed = 0f;
            main.startSize = 0.8f;
            main.gravityModifier = 0.35f;
            main.maxParticles = 100;

            ParticleSystem trail = CreateSystem("Rocket_Trail", rockets.transform);
            ParticleSystem.MainModule trailMain = trail.main;
            trailMain.startLifetime = new ParticleSystem.MinMaxCurve(0.3f, 0.6f);
            trailMain.startSpeed = new ParticleSystem.MinMaxCurve(0f, 1f);
            trailMain.startSize = new ParticleSystem.MinMaxCurve(0.3f, 0.6f);
            trailMain.maxParticles = 2000;
            ParticleSystem.EmissionModule trailEmission = trail.emission;
            trailEmission.rateOverTime = 40f;
            AddFade(trail, 0f);

            ParticleSystem sparks = CreateSystem("Rocket_Burst", rockets.transform);
            ParticleSystem.MainModule sparksMain = sparks.main;
            sparksMain.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 1.9f);
            sparksMain.startSpeed = new ParticleSystem.MinMaxCurve(12f, 18f);
            sparksMain.startSize = new ParticleSystem.MinMaxCurve(0.6f, 1.1f);
            sparksMain.gravityModifier = 0.2f;
            sparksMain.maxParticles = 4000;
            ParticleSystem.EmissionModule sparksEmission = sparks.emission;
            sparksEmission.SetBursts(new[] { new ParticleSystem.Burst(0f, 140) });
            ParticleSystem.ShapeModule sparksShape = sparks.shape;
            sparksShape.enabled = true;
            sparksShape.shapeType = ParticleSystemShapeType.Sphere;
            sparksShape.radius = 0.5f;
            ParticleSystem.LimitVelocityOverLifetimeModule drag = sparks.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.limit = 3f;
            drag.dampen = 0.05f;
            AddFade(sparks, 0.1f);

            ParticleSystem.SubEmittersModule subEmitters = rockets.subEmitters;
            subEmitters.enabled = true;
            subEmitters.AddSubEmitter(trail, ParticleSystemSubEmitterType.Birth, ParticleSystemSubEmitterProperties.InheritColor);
            subEmitters.AddSubEmitter(sparks, ParticleSystemSubEmitterType.Death, ParticleSystemSubEmitterProperties.InheritColor);

            return rockets;
        }

        private Light CreateFlash()
        {
            GameObject holder = new GameObject("Goal_Flash");
            holder.transform.SetParent(transform, false);
            Light flash = holder.AddComponent<Light>();
            flash.type = LightType.Point;
            flash.range = 45f;
            flash.enabled = false;
            return flash;
        }

        /// <summary>
        /// An empty world-space system: it only shows the particles that the code emits.
        /// </summary>
        private ParticleSystem CreateSystem(string systemName, Transform parent)
        {
            GameObject holder = new GameObject(systemName);
            holder.transform.SetParent(parent, false);

            ParticleSystem system = holder.AddComponent<ParticleSystem>();
            // A new system starts playing at once; settings like the duration need it stopped.
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = system.main;
            main.duration = 1f;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startColor = Color.white;

            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTime = 0f;

            ParticleSystem.ShapeModule shape = system.shape;
            shape.enabled = false;

            ParticleSystemRenderer systemRenderer = holder.GetComponent<ParticleSystemRenderer>();
            systemRenderer.sharedMaterial = _material;
            systemRenderer.renderMode = ParticleSystemRenderMode.Billboard;

            system.Play();
            return system;
        }

        /// <summary>Full colour at the start, fading out and shrinking at the end.</summary>
        private static void AddFade(ParticleSystem system, float whiteUntil)
        {
            ParticleSystem.ColorOverLifetimeModule colour = system.colorOverLifetime;
            colour.enabled = true;
            Gradient fade = new Gradient();
            fade.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, whiteUntil), new GradientColorKey(new Color(0.8f, 0.8f, 0.8f), 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.9f, 0.6f), new GradientAlphaKey(0f, 1f) });
            colour.color = fade;

            ParticleSystem.SizeOverLifetimeModule shrink = system.sizeOverLifetime;
            shrink.enabled = true;
            shrink.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.3f));
        }
    }
}
