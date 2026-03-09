// WebcamPixelator.cs
// Webcam capture pipeline: background removal (BodyPix) → sticker effect.

using UnityEngine;

namespace BabaRGS.UnityView.CharacterBuilder
{
    public static class WebcamPixelator
    {
        /// <summary>
        /// Run BodyPix segmentation to remove the background.
        /// Returns an RGBA texture with transparent background.
        /// </summary>
        public static Texture2D RemoveBackground(WebCamTexture cam, BodyPix.BodyDetector detector)
        {
            detector.ProcessImage(cam);

            var maskRT = detector.MaskTexture;
            int mw = maskRT.width;
            int mh = maskRT.height;

            var maskTex = new Texture2D(mw, mh, TextureFormat.RGBA32, false);
            var prevRT = RenderTexture.active;
            RenderTexture.active = maskRT;
            maskTex.ReadPixels(new Rect(0, 0, mw, mh), 0, 0);
            maskTex.Apply();
            RenderTexture.active = prevRT;

            // Center-crop a square from the webcam and resize to mask dimensions.
            int srcSize = Mathf.Min(cam.width, cam.height);
            int srcX = (cam.width - srcSize) / 2;
            int srcY = (cam.height - srcSize) / 2;

            var cropped = new Texture2D(srcSize, srcSize, TextureFormat.RGBA32, false);
            cropped.SetPixels(cam.GetPixels(srcX, srcY, srcSize, srcSize));
            cropped.Apply();

            var resizeRT = RenderTexture.GetTemporary(mw, mh, 0, RenderTextureFormat.ARGB32);
            resizeRT.filterMode = FilterMode.Bilinear;
            Graphics.Blit(cropped, resizeRT);

            var resized = new Texture2D(mw, mh, TextureFormat.RGBA32, false);
            RenderTexture.active = resizeRT;
            resized.ReadPixels(new Rect(0, 0, mw, mh), 0, 0);
            resized.Apply();
            RenderTexture.active = prevRT;
            RenderTexture.ReleaseTemporary(resizeRT);

            var srcPixels = resized.GetPixels();
            var maskPixels = maskTex.GetPixels();
            var resultPixels = new Color[srcPixels.Length];

            for (int i = 0; i < srcPixels.Length; i++)
            {
                var c = srcPixels[i];
                float maskVal = i < maskPixels.Length ? maskPixels[i].r : 0f;
                c.a = maskVal < 0.5f ? 1f : 0f;
                resultPixels[i] = c;
            }

            var result = new Texture2D(mw, mh, TextureFormat.RGBA32, false);
            result.filterMode = FilterMode.Point;
            result.SetPixels(resultPixels);
            result.Apply();

            Object.Destroy(cropped);
            Object.Destroy(resized);
            Object.Destroy(maskTex);

            return result;
        }

        /// <summary>
        /// Crop to the opaque bounding box, scale to outputSize, add an outline.
        /// Returns a sticker-style square texture.
        /// </summary>
        public static Texture2D MakeSticker(Texture2D masked, int outputSize, Color outlineColor, int outlineWidth)
        {
            int w = masked.width;
            int h = masked.height;
            var pixels = masked.GetPixels();

            // Find bounding box of opaque pixels.
            int minX = w, maxX = 0, minY = h, maxY = 0;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    if (pixels[y * w + x].a > 0.1f)
                    {
                        if (x < minX) minX = x;
                        if (x > maxX) maxX = x;
                        if (y < minY) minY = y;
                        if (y > maxY) maxY = y;
                    }
                }
            }

            if (maxX < minX) // No opaque pixels found — return blank.
            {
                var blank = new Texture2D(outputSize, outputSize, TextureFormat.RGBA32, false);
                blank.filterMode = FilterMode.Point;
                var clearPixels = new Color[outputSize * outputSize];
                blank.SetPixels(clearPixels);
                blank.Apply();
                return blank;
            }

            // Add padding and make square.
            int bw = maxX - minX + 1;
            int bh = maxY - minY + 1;
            int pad = Mathf.Max(bw, bh) / 8;
            minX = Mathf.Max(0, minX - pad);
            maxX = Mathf.Min(w - 1, maxX + pad);
            minY = Mathf.Max(0, minY - pad);
            maxY = Mathf.Min(h - 1, maxY + pad);
            bw = maxX - minX + 1;
            bh = maxY - minY + 1;

            // Make square by expanding the shorter side.
            int side = Mathf.Max(bw, bh);
            int cx = minX + bw / 2;
            int cy = minY + bh / 2;
            int halfSide = side / 2;
            minX = Mathf.Max(0, cx - halfSide);
            minY = Mathf.Max(0, cy - halfSide);
            int cropW = Mathf.Min(side, w - minX);
            int cropH = Mathf.Min(side, h - minY);

            // Crop.
            var cropped = new Texture2D(cropW, cropH, TextureFormat.RGBA32, false);
            cropped.SetPixels(masked.GetPixels(minX, minY, cropW, cropH));
            cropped.Apply();

            // Scale to output size.
            var rt = RenderTexture.GetTemporary(outputSize, outputSize, 0, RenderTextureFormat.ARGB32);
            rt.filterMode = FilterMode.Bilinear;
            var prev = RenderTexture.active;
            Graphics.Blit(cropped, rt);
            RenderTexture.active = rt;

            var scaled = new Texture2D(outputSize, outputSize, TextureFormat.RGBA32, false);
            scaled.filterMode = FilterMode.Point;
            scaled.ReadPixels(new Rect(0, 0, outputSize, outputSize), 0, 0);
            scaled.Apply();

            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            Object.Destroy(cropped);

            // Add outline: expand opaque region outward.
            var src = scaled.GetPixels();
            var dst = (Color[])src.Clone();
            int sz = outputSize;

            for (int pass = 0; pass < outlineWidth; pass++)
            {
                var tmp = (Color[])dst.Clone();
                for (int y = 0; y < sz; y++)
                {
                    for (int x = 0; x < sz; x++)
                    {
                        if (dst[y * sz + x].a > 0.1f) continue; // already filled

                        // Check 4-connected neighbors for opaque pixel.
                        bool neighbor = false;
                        if (x > 0 && dst[y * sz + (x - 1)].a > 0.1f) neighbor = true;
                        if (x < sz - 1 && dst[y * sz + (x + 1)].a > 0.1f) neighbor = true;
                        if (y > 0 && dst[(y - 1) * sz + x].a > 0.1f) neighbor = true;
                        if (y < sz - 1 && dst[(y + 1) * sz + x].a > 0.1f) neighbor = true;

                        if (neighbor)
                            tmp[y * sz + x] = outlineColor;
                    }
                }
                dst = tmp;
            }

            scaled.SetPixels(dst);
            scaled.Apply();
            return scaled;
        }

        /// <summary>
        /// Convert texture into a Sprite that fills one grid cell (1 world unit).
        /// </summary>
        public static Sprite ToSprite(Texture2D tex)
        {
            return Sprite.Create(
                tex,
                new Rect(0, 0, tex.width, tex.height),
                new Vector2(0.5f, 0.5f),
                tex.width
            );
        }
    }
}
