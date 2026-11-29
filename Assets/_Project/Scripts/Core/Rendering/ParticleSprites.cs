using UnityEngine;

namespace RockyLeague.Core.Rendering
{
    /// <summary>
    /// Textures for particles, drawn by code so no image file is needed.
    /// Shared by the fire, the goal celebration and the car trails, so the drawing code lives in one place.
    /// </summary>
    public static class ParticleSprites
    {
        /// <summary>A white dot that fades to transparent at the edge.</summary>
        public static Texture2D CreateSoftDot(int size)
        {
            Texture2D dot = new Texture2D(size, size, TextureFormat.RGBA32, false);
            dot.wrapMode = TextureWrapMode.Clamp;
            float centre = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float distance = Vector2.Distance(new Vector2(x, y), new Vector2(centre, centre)) / centre;
                    float alpha = Mathf.Clamp01(1f - distance);
                    dot.SetPixel(x, y, new Color(1f, 1f, 1f, alpha * alpha));
                }
            }

            dot.Apply();
            return dot;
        }
    }
}
