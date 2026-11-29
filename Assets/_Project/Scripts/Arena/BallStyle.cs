using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace RockyLeague.Arena
{
    /// <summary>
    /// Look of the ball: a football pattern of dark metal hexagons and light pentagons with
    /// glowing seams, drawn by code onto a copy of the ball's material. The seams glow
    /// brighter the faster the ball goes, and a fast ball leaves a trail.
    ///
    /// It only reads the ball and never touches its physics (SRP), so <see cref="Ball"/>
    /// keeps being just the physics sphere and this class can be removed without breaking anything.
    /// </summary>
    [RequireComponent(typeof(Ball), typeof(Renderer))]
    public sealed class BallStyle : MonoBehaviour
    {
        private const int TextureWidth = 1024;
        private const int TextureHeight = 512;
        // Half width of the seams, as an angle on the sphere (radians).
        private const float SeamWidth = 0.03f;
        private const float TrailSeconds = 0.25f;
        // A jump bigger than this in one frame is a reset to the centre, not a shot.
        private const float TeleportDistance = 6f;

        [SerializeField, Tooltip("Transparent particle material for the trail. Optional.")]
        private Material _trailMaterial;
        [SerializeField] private Color _hexagonColour = new Color(0.13f, 0.14f, 0.17f);
        [SerializeField] private Color _pentagonColour = new Color(0.92f, 0.93f, 0.96f);
        [SerializeField] private Color _seamColour = new Color(0.2f, 0.85f, 1f);
        [SerializeField, Tooltip("Speed (m/s) at which the seams glow at full strength.")]
        private float _fullGlowSpeed = 35f;
        [SerializeField, Tooltip("Speed (m/s) from which the trail appears.")]
        private float _speedForTrail = 18f;

        private Ball _ball;
        private Material _material;
        private Material _trailCopy;
        private Texture2D _baseMap;
        private Texture2D _emissionMap;
        private TrailRenderer _trail;
        private Vector3 _lastPosition;

        private void Awake()
        {
            _ball = GetComponent<Ball>();
            Renderer ballRenderer = GetComponent<Renderer>();

            DrawPattern(out _baseMap, out _emissionMap);
            _material = new Material(ballRenderer.sharedMaterial);
            _material.SetTexture("_BaseMap", _baseMap);
            _material.SetColor("_BaseColor", Color.white);
            _material.SetTexture("_EmissionMap", _emissionMap);
            _material.EnableKeyword("_EMISSION");
            _material.SetFloat("_Metallic", 0.55f);
            _material.SetFloat("_Smoothness", 0.8f);
            ballRenderer.sharedMaterial = _material;

            if (_trailMaterial != null)
            {
                _trailCopy = new Material(_trailMaterial);
                _trail = CreateTrail();
            }

            _lastPosition = transform.position;
            SetGlow(0f);
        }

        private void LateUpdate()
        {
            float speed = _ball.Velocity.magnitude;
            SetGlow(Mathf.Clamp01(speed / _fullGlowSpeed));

            if (_trail == null)
            {
                return;
            }

            if (Vector3.Distance(transform.position, _lastPosition) > TeleportDistance)
            {
                _trail.Clear();
            }

            _lastPosition = transform.position;
            _trail.emitting = _ball.IsPresent && speed >= _speedForTrail;
        }

        private void OnDestroy()
        {
            // Made by code, so not freed with the scene.
            Destroy(_material);
            Destroy(_trailCopy);
            Destroy(_baseMap);
            Destroy(_emissionMap);
        }

        /// <summary>Seams always glow a little; at full speed they shine white-hot (the bloom picks it up).</summary>
        private void SetGlow(float amount)
        {
            Color colour = Color.Lerp(_seamColour, Color.white, amount * 0.5f);
            float intensity = Mathf.Lerp(1.5f, 6f, amount);
            _material.SetColor("_EmissionColor", colour * intensity);
        }

        private TrailRenderer CreateTrail()
        {
            GameObject holder = new GameObject("Ball_Trail");
            holder.transform.SetParent(transform, false);

            TrailRenderer trail = holder.AddComponent<TrailRenderer>();
            trail.time = TrailSeconds;
            trail.minVertexDistance = 0.2f;
            trail.widthCurve = AnimationCurve.Linear(0f, _ball.Radius * 1.6f, 1f, 0f);
            trail.startColor = new Color(_seamColour.r, _seamColour.g, _seamColour.b, 0.6f);
            trail.endColor = new Color(_seamColour.r, _seamColour.g, _seamColour.b, 0f);
            trail.sharedMaterial = _trailCopy;
            trail.shadowCastingMode = ShadowCastingMode.Off;
            trail.receiveShadows = false;
            trail.emitting = false;
            return trail;
        }

        /// <summary>
        /// Draws the pattern of a classic football (a truncated icosahedron) onto the sphere's
        /// UV map. Every pixel is a direction on the sphere; it belongs to the panel whose centre
        /// is closest, and it is a seam when two panel centres are almost equally close.
        /// The 12 pentagons sit on the corners of an icosahedron and the 20 hexagons on the
        /// corners of a dodecahedron.
        /// </summary>
        private void DrawPattern(out Texture2D baseMap, out Texture2D emissionMap)
        {
            List<Vector3> pentagons = IcosahedronCorners();
            List<Vector3> hexagons = DodecahedronCorners();
            Color[] basePixels = new Color[TextureWidth * TextureHeight];
            Color[] glowPixels = new Color[TextureWidth * TextureHeight];

            for (int y = 0; y < TextureHeight; y++)
            {
                float latitude = ((y + 0.5f) / TextureHeight - 0.5f) * Mathf.PI;
                for (int x = 0; x < TextureWidth; x++)
                {
                    float longitude = (x + 0.5f) / TextureWidth * 2f * Mathf.PI;
                    Vector3 direction = new Vector3(
                        Mathf.Cos(latitude) * Mathf.Cos(longitude),
                        Mathf.Sin(latitude),
                        Mathf.Cos(latitude) * Mathf.Sin(longitude));

                    float closest = -2f;
                    float second = -2f;
                    bool closestIsPentagon = false;
                    FindClosest(direction, pentagons, true, ref closest, ref second, ref closestIsPentagon);
                    FindClosest(direction, hexagons, false, ref closest, ref second, ref closestIsPentagon);

                    // Angle between the two nearest panels: zero right on the border between them.
                    float gap = Mathf.Acos(Mathf.Clamp(second, -1f, 1f)) - Mathf.Acos(Mathf.Clamp(closest, -1f, 1f));
                    float seam = 1f - Mathf.SmoothStep(0f, 1f, gap / SeamWidth);
                    float halo = 1f - Mathf.SmoothStep(0f, 1f, gap / (SeamWidth * 3f));

                    Color panel = closestIsPentagon ? _pentagonColour : _hexagonColour;
                    int index = y * TextureWidth + x;
                    basePixels[index] = Color.Lerp(panel, Color.black, seam * 0.8f);
                    float glow = Mathf.Max(seam, halo * 0.25f);
                    glowPixels[index] = new Color(glow, glow, glow, 1f);
                }
            }

            baseMap = CreateTexture(basePixels);
            emissionMap = CreateTexture(glowPixels);
        }

        private static void FindClosest(Vector3 direction, List<Vector3> centres, bool arePentagons, ref float closest, ref float second, ref bool closestIsPentagon)
        {
            foreach (Vector3 centre in centres)
            {
                float alignment = Vector3.Dot(direction, centre);
                if (alignment > closest)
                {
                    second = closest;
                    closest = alignment;
                    closestIsPentagon = arePentagons;
                }
                else if (alignment > second)
                {
                    second = alignment;
                }
            }
        }

        private static Texture2D CreateTexture(Color[] pixels)
        {
            Texture2D texture = new Texture2D(TextureWidth, TextureHeight, TextureFormat.RGBA32, true);
            texture.wrapModeU = TextureWrapMode.Repeat;
            texture.wrapModeV = TextureWrapMode.Clamp;
            texture.anisoLevel = 4;
            texture.SetPixels(pixels);
            texture.Apply(true);
            return texture;
        }

        private static List<Vector3> IcosahedronCorners()
        {
            float phi = (1f + Mathf.Sqrt(5f)) * 0.5f;
            List<Vector3> corners = new List<Vector3>();
            foreach (float a in new[] { -1f, 1f })
            {
                foreach (float b in new[] { -phi, phi })
                {
                    corners.Add(new Vector3(0f, a, b).normalized);
                    corners.Add(new Vector3(a, b, 0f).normalized);
                    corners.Add(new Vector3(b, 0f, a).normalized);
                }
            }

            return corners;
        }

        private static List<Vector3> DodecahedronCorners()
        {
            float phi = (1f + Mathf.Sqrt(5f)) * 0.5f;
            float inverse = 1f / phi;
            List<Vector3> corners = new List<Vector3>();
            foreach (float a in new[] { -1f, 1f })
            {
                foreach (float b in new[] { -1f, 1f })
                {
                    foreach (float c in new[] { -1f, 1f })
                    {
                        corners.Add(new Vector3(a, b, c).normalized);
                    }

                    corners.Add(new Vector3(0f, a * inverse, b * phi).normalized);
                    corners.Add(new Vector3(a * inverse, b * phi, 0f).normalized);
                    corners.Add(new Vector3(a * phi, 0f, b * inverse).normalized);
                }
            }

            return corners;
        }
    }
}
