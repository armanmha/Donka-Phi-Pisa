using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem.UI;
#endif

namespace DonkaPhiPisa.TitleScreen.EditorTools
{
    /// <summary>
    /// Tools > Donka Phi Pisa > Title Screen > Build Title Menu: builds the title screen UI in the open scene from
    /// the Photoshop mockup's numbers (1920x1080 canvas, positions measured from its top-left corner).
    ///
    ///   Main      Play, Settings (opens the team's Settings board), Credits, Quit
    ///   Play      Host Online, Host on Wi-Fi, Browse Lobbies, Join by IP, Back
    ///   Join IP   IP Address [text box], Join, Back
    ///   Credits   text, Back
    ///   plus the logo, and ● REC / timestamp in the corners.
    ///
    /// Running it again replaces the old "Title Menu Canvas", so retune the numbers below and rebuild.
    /// </summary>
    public static class TitleMenuBuilder
    {
        private const string UiFolder = "Assets/SourceFiles/TitleScreen/UI";
        private const string FontsFolder = UiFolder + "/Fonts";
        private const string GeneratedFolder = UiFolder + "/Generated";
        private const string LogoPath = UiFolder + "/LOGO_DPP.png";
        private const string MoveSoundPath = "Assets/SourceFiles/TitleScreen/Audio/CUT menu move sound.mp3";
        private const string SelectSoundPath = "Assets/SourceFiles/TitleScreen/Audio/CUT menu select sound.mp3";
        private const string CanvasName = "Title Menu Canvas";

        // ---------------- the mockup's numbers (pixels on the 1920x1080 canvas, from the top-left) ----------------

        private const float ListX = 164f;           // left edge of every list item (the indent under ΔΦΠ)
        private const float FirstRowY = 534f;       // centre of the first item
        private const float RowSpacing = 85f;       // centre to centre
        private const float BackY = 919f;           // Back always sits here on submenus
        private const float ValueX = 505f;          // second column: text boxes (sliders and toggles later)
        private const float Margin = 96f;           // safe margin the camcorder corners hug

        private const float ItemSize = 32f;         // list item font size
        private const float ArrowOffset = -26f;     // ▶ centre, from the item's left edge
        private const float ArrowW = 18f, ArrowH = 20f;
        private const float BoxW = 280f, BoxH = 52f;
        private const float CamTextSize = 34f;

        private static readonly Color Bone = new Color(0.93f, 0.89f, 0.78f, 1f);
        private static readonly Color BoneDim = new Color(0.93f, 0.89f, 0.78f, 0.65f);
        private static readonly Color Red = new Color(0.8f, 0.27f, 0.2f, 1f);
        private static readonly Color RecRed = new Color(0.9f, 0.12f, 0.12f, 1f);

        private static TMP_FontAsset _brush, _vcr;
        private static Sprite _triangle, _circle, _logo;

        [MenuItem("Tools/Donka Phi Pisa/Title Screen/Build Title Menu", priority = 40)]
        public static void Build()
        {
            if (Application.isPlaying)
            {
                Debug.LogWarning("[Title Menu] Leave Play mode first: changes made during Play are thrown away.");
                return;
            }
            if (EditorSceneManager.GetActiveScene().name != "TitleScreen" &&
                !EditorUtility.DisplayDialog("Build Title Menu",
                    $"The open scene is \"{EditorSceneManager.GetActiveScene().name}\", not TitleScreen. Build the menu here anyway?",
                    "Build", "Cancel"))
                return;

            PrepareAssets();

            GameObject old = GameObject.Find(CanvasName);
            if (old != null) Undo.DestroyObjectImmediate(old);
            EnsureEventSystem();

            // canvas
            var canvasGo = new GameObject(CanvasName, typeof(RectTransform));
            Undo.RegisterCreatedObjectUndo(canvasGo, "Build Title Menu");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();
            canvasGo.AddComponent<CanvasGroup>();
            var menu = canvasGo.AddComponent<TitleMenu>();
            var actions = canvasGo.AddComponent<TitleMenuActions>();
            var source = canvasGo.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f; // 2D: same volume wherever the camera is
            menu.sounds = source;
            menu.moveSound = AssetDatabase.LoadAssetAtPath<AudioClip>(MoveSoundPath);
            menu.selectSound = AssetDatabase.LoadAssetAtPath<AudioClip>(SelectSoundPath);
            if (menu.moveSound == null) Debug.LogWarning($"[Title Menu] No move sound at {MoveSoundPath}.");
            if (menu.selectSound == null) Debug.LogWarning($"[Title Menu] No select sound at {SelectSoundPath}.");
            Transform root = canvasGo.transform;

            // logo: exported at full canvas size, so it simply covers the canvas and lands where it was designed
            var logo = NewUI("Logo", root);
            Stretch(logo);
            var logoImage = logo.gameObject.AddComponent<Image>();
            logoImage.sprite = _logo;
            logoImage.raycastTarget = false;
            if (logoImage.sprite == null) Debug.LogWarning($"[Title Menu] No logo image at {LogoPath}.");

            // screens
            Transform main = NewScreen("Screen - Main", root);
            Transform play = NewScreen("Screen - Play", root);
            Transform joinIp = NewScreen("Screen - Join IP", root);
            Transform credits = NewScreen("Screen - Credits", root);

            // Main
            var mainItems = new List<Selectable>
            {
                Button(main, "Play", Row(0), b => UnityEventTools.AddObjectPersistentListener(b.onClick, menu.OpenScreen, play.gameObject)),
                Button(main, "Settings", Row(1), b => UnityEventTools.AddPersistentListener(b.onClick, actions.OpenSettings)),
                Button(main, "Credits", Row(2), b => UnityEventTools.AddObjectPersistentListener(b.onClick, menu.OpenScreen, credits.gameObject)),
                Button(main, "Quit", Row(3), b => UnityEventTools.AddPersistentListener(b.onClick, actions.Quit)),
            };
            LinkVertically(mainItems);

            // Play
            var playItems = new List<Selectable>
            {
                Button(play, "Host Online", Row(0), b => UnityEventTools.AddPersistentListener(b.onClick, actions.HostOnline)),
                Button(play, "Host on Wi-Fi", Row(1), b => UnityEventTools.AddPersistentListener(b.onClick, actions.HostWifi)),
                Button(play, "Browse Lobbies", Row(2), b => UnityEventTools.AddPersistentListener(b.onClick, actions.BrowseLobbies)),
                Button(play, "Join by IP", Row(3), b => UnityEventTools.AddObjectPersistentListener(b.onClick, menu.OpenScreen, joinIp.gameObject)),
                BackButton(play, menu),
            };
            LinkVertically(playItems);

            // Join by IP
            TMP_InputField field = TextBox(joinIp, "IP Address", Row(0), "192.168.1.24");
            actions.ipField = field;
            var joinItems = new List<Selectable>
            {
                field,
                Button(joinIp, "Join", Row(1), b => UnityEventTools.AddPersistentListener(b.onClick, actions.JoinByIP)),
                BackButton(joinIp, menu),
            };
            LinkVertically(joinItems);

            // Credits
            var creditsText = Text(credits, "Credits Text", ListX, Row(0) - 20f, 1000f, 330f, _vcr, 28f, Bone, TextAlignmentOptions.TopLeft);
            creditsText.rectTransform.pivot = new Vector2(0f, 1f);
            creditsText.text =
                "Team: Friendslop  -  CS 180\n\n" +
                "[team names here, contributions, props used, etc]";
            LinkVertically(new List<Selectable> { BackButton(credits, menu) });

            // camcorder corners
            var overlay = NewUI("Camcorder Overlay", root);
            Stretch(overlay);
            var cam = overlay.gameObject.AddComponent<CamcorderOverlay>();
            var rec = Text(overlay, "REC", 1920f - Margin, Margin + 20f, 120f, 44f, _vcr, CamTextSize, Color.white, TextAlignmentOptions.Right);
            rec.rectTransform.pivot = new Vector2(1f, 0.5f);
            rec.text = "REC";
            var dot = NewUI("REC Dot", overlay);
            Place(dot, 1920f - Margin - 76f, Margin + 20f, 22f, 22f, new Vector2(0.5f, 0.5f));
            var dotImage = dot.gameObject.AddComponent<Image>();
            dotImage.sprite = _circle;
            dotImage.color = RecRed;
            dotImage.raycastTarget = false;
            var stamp = Text(overlay, "Timestamp", 1920f - Margin, 1080f - Margin - 20f, 600f, 44f, _vcr, CamTextSize, Color.white, TextAlignmentOptions.Right);
            stamp.rectTransform.pivot = new Vector2(1f, 0.5f);
            stamp.text = "NOV 08 2004  11:47:23 PM";
            cam.recDot = dotImage;
            cam.timestamp = stamp;

            menu.firstScreen = main.gameObject;
            play.gameObject.SetActive(false);
            joinIp.gameObject.SetActive(false);
            credits.gameObject.SetActive(false);

            Selection.activeGameObject = canvasGo;
            EditorSceneManager.MarkSceneDirty(canvasGo.scene);
            Debug.Log("[Title Menu] Built. Press Play to try it, then save the scene (Ctrl+S).");
        }

        private static float Row(int index) => FirstRowY + index * RowSpacing;

        // ---------------- items ----------------

        private static Button Button(Transform screen, string text, float y, System.Action<Button> wire)
        {
            RectTransform item = NewUI(text, screen);
            Place(item, ListX, y, 520f, 60f, new Vector2(0f, 0.5f));
            var hitArea = item.gameObject.AddComponent<Image>();
            hitArea.color = new Color(0f, 0f, 0f, 0f); // invisible, just catches the mouse

            TMP_Text label = ItemLabel(item, text);
            Graphic arrow = Arrow(item);

            var button = item.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.targetGraphic = hitArea;
            var look = item.gameObject.AddComponent<TitleMenuItem>();
            look.label = label;
            look.arrow = arrow;
            wire(button);
            return button;
        }

        private static Button BackButton(Transform screen, TitleMenu menu)
        {
            Button back = Button(screen, "Back", BackY, b => UnityEventTools.AddPersistentListener(b.onClick, menu.Back));
            back.GetComponent<TitleMenuItem>().isBack = true;
            return back;
        }

        private static TMP_InputField TextBox(Transform screen, string labelText, float y, string placeholderText)
        {
            // label + ▶ in the list column, the box itself in the value column
            RectTransform row = NewUI(labelText, screen);
            Place(row, ListX, y, 320f, 60f, new Vector2(0f, 0.5f));
            TMP_Text label = ItemLabel(row, labelText);
            Graphic arrow = Arrow(row);

            RectTransform box = NewUI(labelText + " Box", screen);
            Place(box, ValueX, y, BoxW, BoxH, new Vector2(0f, 0.5f));
            var outline = box.gameObject.AddComponent<Image>();
            outline.color = Bone;

            RectTransform inside = NewUI("Inside", box);
            Stretch(inside, 2f);
            var insideImage = inside.gameObject.AddComponent<Image>();
            insideImage.color = new Color(0f, 0f, 0f, 0.5f);
            insideImage.raycastTarget = false;

            RectTransform area = NewUI("Text Area", box);
            Stretch(area, 14f, 4f);
            area.gameObject.AddComponent<RectMask2D>();
            TMP_Text placeholder = Text(area, "Placeholder", 0f, 0f, 0f, 0f, _vcr, 30f, new Color(1f, 1f, 1f, 0.35f), TextAlignmentOptions.Left);
            Stretch(placeholder.rectTransform);
            placeholder.text = placeholderText;
            TMP_Text typed = Text(area, "Text", 0f, 0f, 0f, 0f, _vcr, 30f, Color.white, TextAlignmentOptions.Left);
            Stretch(typed.rectTransform);

            var field = box.gameObject.AddComponent<TMP_InputField>();
            field.textViewport = area;
            field.textComponent = typed;
            field.placeholder = placeholder;
            field.targetGraphic = outline;
            field.transition = Selectable.Transition.None;
            field.characterLimit = 21; // an IPv4 address with a :port
            field.shouldActivateOnSelect = false; // arrow keys move past it; Enter or a click starts typing
            field.customCaretColor = true;
            field.caretColor = Color.white;
            field.caretWidth = 3;
            field.selectionColor = new Color(Red.r, Red.g, Red.b, 0.5f);

            var look = box.gameObject.AddComponent<TitleMenuItem>();
            look.label = label;
            look.arrow = arrow;
            return field;
        }

        private static TMP_Text ItemLabel(RectTransform item, string text)
        {
            TMP_Text label = Text(item, "Label", 0f, 0f, 0f, 0f, _brush, ItemSize, BoneDim, TextAlignmentOptions.Left);
            Stretch(label.rectTransform);
            label.text = text;
            return label;
        }

        private static Graphic Arrow(RectTransform item)
        {
            RectTransform arrow = NewUI("Arrow", item);
            arrow.anchorMin = arrow.anchorMax = new Vector2(0f, 0.5f);
            arrow.pivot = new Vector2(0.5f, 0.5f);
            arrow.anchoredPosition = new Vector2(ArrowOffset, 0f);
            arrow.sizeDelta = new Vector2(ArrowW, ArrowH);
            var image = arrow.gameObject.AddComponent<Image>();
            image.sprite = _triangle;
            image.color = Red;
            image.raycastTarget = false;
            image.enabled = false;
            return image;
        }

        private static void LinkVertically(List<Selectable> items)
        {
            for (int i = 0; i < items.Count; i++)
            {
                Navigation nav = items[i].navigation;
                nav.mode = Navigation.Mode.Explicit;
                nav.selectOnUp = items[(i - 1 + items.Count) % items.Count];
                nav.selectOnDown = items[(i + 1) % items.Count];
                nav.selectOnLeft = nav.selectOnRight = null;
                items[i].navigation = nav;
            }
        }

        // ---------------- UI helpers ----------------

        private static Transform NewScreen(string name, Transform root)
        {
            RectTransform screen = NewUI(name, root);
            Stretch(screen);
            return screen;
        }

        private static RectTransform NewUI(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = LayerMask.NameToLayer("UI");
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        /// <summary>Places a rect by mockup coordinates: x, y from the canvas's top-left, y measured downward.</summary>
        private static void Place(RectTransform rt, float x, float y, float w, float h, Vector2 pivot)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = pivot;
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
        }

        private static void Stretch(RectTransform rt, float insetX = 0f, float insetY = -1f)
        {
            if (insetY < 0f) insetY = insetX;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(insetX, insetY);
            rt.offsetMax = new Vector2(-insetX, -insetY);
        }

        private static TMP_Text Text(Transform parent, string name, float x, float y, float w, float h,
            TMP_FontAsset font, float size, Color color, TextAlignmentOptions alignment)
        {
            RectTransform rt = NewUI(name, parent);
            Place(rt, x, y, w, h, new Vector2(0f, 0.5f));
            var text = rt.gameObject.AddComponent<TextMeshProUGUI>();
            text.font = font;
            text.fontSize = size;
            text.color = color;
            text.alignment = alignment;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.raycastTarget = false;
            return text;
        }

        private static void EnsureEventSystem()
        {
            if (Object.FindAnyObjectByType<EventSystem>() != null) return;
            var go = new GameObject("EventSystem", typeof(EventSystem));
#if ENABLE_INPUT_SYSTEM
            go.AddComponent<InputSystemUIInputModule>();
#else
            go.AddComponent<StandaloneInputModule>();
#endif
            Undo.RegisterCreatedObjectUndo(go, "Build Title Menu");
        }

        // ---------------- assets: font assets, ▶ and ● sprites, logo import ----------------

        private static void PrepareAssets()
        {
            if (!AssetDatabase.IsValidFolder(GeneratedFolder))
                AssetDatabase.CreateFolder(UiFolder, "Generated");

            _vcr = FontAsset(FontsFolder + "/VT323-Regular.ttf", FontsFolder + "/VT323 SDF.asset");
            _brush = FontAsset(FontsFolder + "/Bloodseeker-Demo.ttf", FontsFolder + "/Bloodseeker SDF.asset");

            // the Bloodseeker demo has no - ' / , ( ) : + ° : borrow them from VT323, then TMP's default font
            if (_brush != null)
            {
                var fallbacks = new List<TMP_FontAsset>();
                if (_vcr != null) fallbacks.Add(_vcr);
                var liberation = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset");
                if (liberation != null) fallbacks.Add(liberation);
                _brush.fallbackFontAssetTable = fallbacks;
                EditorUtility.SetDirty(_brush);
            }

            _triangle = GeneratedSprite(GeneratedFolder + "/Triangle.png", Triangle);
            _circle = GeneratedSprite(GeneratedFolder + "/Circle.png", Circle);

            _logo = LinearLogo(LogoPath, GeneratedFolder + "/Logo (linear).png");

            AssetDatabase.SaveAssets();
        }

        private static TMP_FontAsset FontAsset(string fontPath, string assetPath)
        {
            var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(assetPath);
            if (existing != null) return existing;

            var font = AssetDatabase.LoadAssetAtPath<Font>(fontPath);
            if (font == null)
            {
                Debug.LogWarning($"[Title Menu] Font not found: {fontPath}");
                return TMP_Settings.defaultFontAsset;
            }

            TMP_FontAsset asset = TMP_FontAsset.CreateFontAsset(font, 90, 9, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic);
            asset.name = Path.GetFileNameWithoutExtension(assetPath);
            AssetDatabase.CreateAsset(asset, assetPath);
            asset.atlasTextures[0].name = asset.name + " Atlas";
            AssetDatabase.AddObjectToAsset(asset.atlasTextures[0], asset);
            asset.material.name = asset.name + " Material";
            AssetDatabase.AddObjectToAsset(asset.material, asset);
            AssetDatabase.SaveAssets();
            return asset;
        }

        /// <summary>
        /// The project renders in Linear colour space, which blends soft, half-transparent edges much brighter than
        /// Photoshop does, so the brush lettering's feathered edges turn into a glow. This copy raises each pixel's
        /// alpha to the power 2.2, which makes it blend in Unity the way it looks in Photoshop. Remade whenever the
        /// exported logo is newer than the copy, so re-exporting from Photoshop just works.
        /// </summary>
        private static Sprite LinearLogo(string sourcePath, string copyPath)
        {
            if (!File.Exists(sourcePath)) return null;
            if (!File.Exists(copyPath) || File.GetLastWriteTimeUtc(sourcePath) > File.GetLastWriteTimeUtc(copyPath))
            {
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                tex.LoadImage(File.ReadAllBytes(sourcePath));
                Color32[] pixels = tex.GetPixels32();
                for (int i = 0; i < pixels.Length; i++)
                    pixels[i].a = (byte)Mathf.RoundToInt(Mathf.Pow(pixels[i].a / 255f, 2.2f) * 255f);
                tex.SetPixels32(pixels);
                File.WriteAllBytes(copyPath, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(copyPath);
            }

            if (AssetImporter.GetAtPath(copyPath) is TextureImporter importer &&
                (importer.textureType != TextureImporterType.Sprite || importer.textureCompression != TextureImporterCompression.Uncompressed))
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false;
                importer.textureCompression = TextureImporterCompression.Uncompressed; // keeps the brush edges crisp
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(copyPath);
        }

        private delegate float Shape(float x, float y); // inside = 1, outside = 0, for x, y in 0..1

        private static float Triangle(float x, float y) => x >= 0.1f && x <= 0.9f && Mathf.Abs(y - 0.5f) <= (0.9f - x) * 0.5f / 0.8f * 0.9f ? 1f : 0f;
        private static float Circle(float x, float y) => (x - 0.5f) * (x - 0.5f) + (y - 0.5f) * (y - 0.5f) <= 0.2025f ? 1f : 0f;

        private static Sprite GeneratedSprite(string path, Shape shape)
        {
            if (!File.Exists(path))
            {
                const int size = 64, samples = 4; // 4x4 supersampling for smooth edges
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                for (int py = 0; py < size; py++)
                for (int px = 0; px < size; px++)
                {
                    float cover = 0f;
                    for (int sy = 0; sy < samples; sy++)
                    for (int sx = 0; sx < samples; sx++)
                        cover += shape((px + (sx + 0.5f) / samples) / size, (py + (sy + 0.5f) / samples) / size);
                    tex.SetPixel(px, py, new Color(1f, 1f, 1f, cover / (samples * samples)));
                }
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(path);
            }

            if (AssetImporter.GetAtPath(path) is TextureImporter importer &&
                (importer.textureType != TextureImporterType.Sprite || importer.spriteImportMode != SpriteImportMode.Single))
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }
    }
}
