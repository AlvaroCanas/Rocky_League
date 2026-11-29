using UnityEngine;

namespace RockyLeague.Car
{
    /// <summary>
    /// Paints the body of a car in its team colour. The car model takes every colour from a
    /// small colour map texture; this class makes a copy of that texture where only the red
    /// body pixels change hue, so the windows, wheels and lights keep their colours and the
    /// shading of the body stays the same.
    ///
    /// The car itself does not know about teams: whoever builds the match calls
    /// <see cref="Paint"/> with the colour it wants (the MatchFactory does).
    /// </summary>
    public sealed class CarPaint : MonoBehaviour
    {
        // Which pixels count as body paint: red (hue close to 0) and clearly coloured.
        private const float HueTolerance = 0.03f;
        private const float MinSaturation = 0.4f;

        private Material _paintedMaterial;
        private Texture2D _paintedTexture;

        /// <summary>Gives the body this colour. Can be called again to repaint.</summary>
        public void Paint(Color colour)
        {
            MeshRenderer[] meshRenderers = GetComponentsInChildren<MeshRenderer>();
            if (meshRenderers.Length == 0)
            {
                return;
            }

            Material original = meshRenderers[0].sharedMaterial;
            Texture2D colourMap = original != null ? original.GetTexture("_BaseMap") as Texture2D : null;
            if (colourMap == null)
            {
                Debug.LogWarning($"{nameof(CarPaint)} on '{name}' found no colour map to paint.", this);
                return;
            }

            ReleaseCopies();
            _paintedTexture = Recolour(colourMap, colour);
            _paintedMaterial = new Material(original);
            _paintedMaterial.SetTexture("_BaseMap", _paintedTexture);

            foreach (MeshRenderer meshRenderer in meshRenderers)
            {
                if (meshRenderer.sharedMaterial == original)
                {
                    meshRenderer.sharedMaterial = _paintedMaterial;
                }
            }
        }

        private void OnDestroy()
        {
            ReleaseCopies();
        }

        private void ReleaseCopies()
        {
            // Made by code, so not freed with the scene.
            if (_paintedMaterial != null)
            {
                Destroy(_paintedMaterial);
            }
            if (_paintedTexture != null)
            {
                Destroy(_paintedTexture);
            }
        }

        private static Texture2D Recolour(Texture2D source, Color colour)
        {
            Color.RGBToHSV(colour, out float hue, out float saturation, out float _);
            Texture2D copy = ReadableCopy(source);
            Color32[] pixels = copy.GetPixels32();

            for (int i = 0; i < pixels.Length; i++)
            {
                Color.RGBToHSV(pixels[i], out float pixelHue, out float pixelSaturation, out float pixelValue);
                bool isRed = pixelHue <= HueTolerance || pixelHue >= 1f - HueTolerance;
                if (isRed && pixelSaturation >= MinSaturation)
                {
                    // Keep the brightness of the pixel, so the shading of the body survives.
                    Color painted = Color.HSVToRGB(hue, saturation, pixelValue);
                    pixels[i] = new Color32((byte)(painted.r * 255f), (byte)(painted.g * 255f), (byte)(painted.b * 255f), pixels[i].a);
                }
            }

            copy.SetPixels32(pixels);
            copy.Apply();
            return copy;
        }

        /// <summary>
        /// The model's texture is not readable from code, so it is drawn on the GPU into a
        /// temporary render texture and read back from there.
        /// </summary>
        private static Texture2D ReadableCopy(Texture2D source)
        {
            RenderTexture temporary = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(source, temporary);

            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = temporary;
            Texture2D copy = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false);
            copy.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
            copy.Apply();
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(temporary);

            copy.filterMode = source.filterMode;
            copy.wrapMode = source.wrapMode;
            return copy;
        }
    }
}
