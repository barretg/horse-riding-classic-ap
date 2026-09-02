using System;
using System.IO;
using System.Reflection;
using HorseRidingClassic.Source.Apples;
using UnityEngine;

namespace HorseRidingClassic.Archipelago
{
    /// <summary>
    /// Swaps the apple artwork for a PNG dropped next to the plugin.
    /// </summary>
    /// <remarks>
    /// The apples are billboarded sprites drawn from a single 1280x1025 texture
    /// named Apple, so reskinning them is a sprite swap and nothing more. Nothing
    /// in the game files is modified: the replacement is loaded at runtime, so
    /// Steam file verification stays clean and uninstalling is still just
    /// deleting the BepInEx folder.
    /// <para>
    /// A replacement of a different resolution keeps the same on-screen size,
    /// because the pixels-per-unit is scaled to match. Only the sprite the
    /// original apples use is touched, matched by name, so a mismatched image
    /// cannot silently repaint something else.
    /// </para>
    /// </remarks>
    public static class AppleSkin
    {
        public const string DefaultFileName = "Archipelapple.png";
        const string OriginalSpriteName = "Apple";

        static Sprite replacement;
        static bool attempted;
        static bool warned;

        /// <summary>Where the plugin looks for the replacement image.</summary>
        public static string ExpectedPath
        {
            get
            {
                var assembly = Assembly.GetExecutingAssembly().Location;
                var directory = string.IsNullOrEmpty(assembly)
                    ? Directory.GetCurrentDirectory()
                    : Path.GetDirectoryName(assembly);

                var configured = ApConfig.AppleArtFile == null
                    ? DefaultFileName
                    : ApConfig.AppleArtFile.Value;
                if (string.IsNullOrEmpty(configured))
                {
                    configured = DefaultFileName;
                }

                return Path.Combine(directory, configured);
            }
        }

        public static bool HasReplacement
        {
            get { return replacement != null; }
        }

        /// <summary>
        /// Repaints one apple, if a replacement is available. Cheap enough to
        /// call from Awake on every apple: after the first call the texture is
        /// cached and this is a component walk and a reference compare.
        /// </summary>
        public static void Apply(Apple apple)
        {
            if (apple == null || !ApConfig.ReplaceAppleArt.Value)
            {
                return;
            }

            var renderers = apple.GetComponentsInChildren<SpriteRenderer>(true);
            foreach (var renderer in renderers)
            {
                var current = renderer.sprite;
                if (current == null || current == replacement)
                {
                    continue;
                }

                if (current.name != OriginalSpriteName)
                {
                    continue;
                }

                var sprite = Load(current);
                if (sprite == null)
                {
                    return;
                }

                renderer.sprite = sprite;
            }
        }

        static Sprite Load(Sprite original)
        {
            if (replacement != null)
            {
                return replacement;
            }

            if (attempted)
            {
                return null;
            }

            attempted = true;
            var path = ExpectedPath;
            if (!File.Exists(path))
            {
                // Not an error. Most players will never add one.
                return null;
            }

            try
            {
                var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false)
                {
                    name = "AP Apple",
                    filterMode = original.texture.filterMode,
                    wrapMode = original.texture.wrapMode,
                };

                if (!DecodeInto(texture, File.ReadAllBytes(path)))
                {
                    Warn("could not decode " + path + "; it must be a PNG or JPG");
                    return null;
                }

                // Scale pixels-per-unit with the width so a higher or lower
                // resolution replacement still occupies the same space in world.
                var originalWidth = original.rect.width;
                var scale = originalWidth > 0f ? texture.width / originalWidth : 1f;
                var pixelsPerUnit = original.pixelsPerUnit * scale;

                var pivot = new Vector2(
                    original.rect.width > 0f ? original.pivot.x / original.rect.width : 0.5f,
                    original.rect.height > 0f ? original.pivot.y / original.rect.height : 0.5f);

                replacement = Sprite.Create(
                    texture,
                    new Rect(0f, 0f, texture.width, texture.height),
                    pivot,
                    pixelsPerUnit);
                replacement.name = OriginalSpriteName;

                if (GameRefs.Log != null)
                {
                    GameRefs.Log.LogInfo(
                        "apple art replaced from " + path + " ("
                        + texture.width + "x" + texture.height + ")");
                }

                return replacement;
            }
            catch (Exception error)
            {
                Warn("failed to load " + path + ": " + error.Message);
                return null;
            }
        }

        static MethodInfo loadImage;

        /// <summary>
        /// UnityEngine.ImageConversion.LoadImage(Texture2D, byte[], bool), reached
        /// by reflection.
        /// </summary>
        /// <remarks>
        /// Referencing the module at compile time would pull Unity 6's
        /// netstandard 2.1 into a net472 build, and its newer ReadOnlySpan
        /// overload is not expressible there. One reflected lookup, cached, is a
        /// cheaper price than shadowing the framework facades for one method.
        /// </remarks>
        static bool DecodeInto(Texture2D texture, byte[] bytes)
        {
            if (loadImage == null)
            {
                var type = typeof(Texture2D).Assembly.GetType("UnityEngine.ImageConversion")
                           ?? Type.GetType("UnityEngine.ImageConversion, UnityEngine.ImageConversionModule");
                if (type == null)
                {
                    Warn("UnityEngine.ImageConversion is missing; cannot load a replacement image");
                    return false;
                }

                loadImage = type.GetMethod(
                    "LoadImage",
                    BindingFlags.Public | BindingFlags.Static,
                    null,
                    new[] { typeof(Texture2D), typeof(byte[]), typeof(bool) },
                    null);

                if (loadImage == null)
                {
                    Warn("ImageConversion.LoadImage(Texture2D, byte[], bool) is missing");
                    return false;
                }
            }

            var result = loadImage.Invoke(null, new object[] { texture, bytes, false });
            return result is bool && (bool)result;
        }

        static void Warn(string message)
        {
            if (warned || GameRefs.Log == null)
            {
                return;
            }

            warned = true;
            GameRefs.Log.LogWarning(message);
        }
    }
}
