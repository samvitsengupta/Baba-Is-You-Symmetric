// DiceBearClient.cs
// Fetches pixel art avatars from the free DiceBear API.
// No API key required. https://www.dicebear.com

using System;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace BabaRGS.UnityView.CharacterBuilder
{
    public static class DiceBearClient
    {
        public static readonly string[] Styles =
        {
            "pixel-art",
            "adventurer",
            "lorelei",
            "bottts",
            "fun-emoji",
        };

        /// <summary>
        /// Fetch a deterministic avatar PNG from DiceBear.
        /// Same seed + style always produces the same image.
        /// </summary>
        public static async Task<Texture2D> FetchAvatar(string seed, string style = "pixel-art", int size = 128)
        {
            size = Mathf.Clamp(size, 16, 256);
            string url = $"https://api.dicebear.com/9.x/{Uri.EscapeDataString(style)}/png?seed={Uri.EscapeDataString(seed)}&size={size}";

            using var request = UnityWebRequestTexture.GetTexture(url);
            var op = request.SendWebRequest();

            while (!op.isDone)
                await Task.Yield();

            if (request.result != UnityWebRequest.Result.Success)
            {
                Debug.LogWarning($"DiceBear request failed: {request.error}");
                return null;
            }

            var tex = DownloadHandlerTexture.GetContent(request);
            tex.filterMode = FilterMode.Point;
            return tex;
        }
    }
}
