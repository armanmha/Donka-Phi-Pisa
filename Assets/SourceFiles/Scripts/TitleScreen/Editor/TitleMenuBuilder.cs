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
using DonkaPhiPisa.UI;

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
        private const string AmbiencePath = "Assets/SourceFiles/TitleScreen/Audio/horrorThemeMainmenu.mp3";
        private const string AmbienceName = "Title Ambience";
        private const float AmbienceVolume = 0.5f;
        private const string CanvasName = "Title Menu Canvas";

        // ---------------- the mockup's numbers (pixels on the 1920x1080 canvas, from the top-left) ----------------

        private const float ListX = 164f;           // left edge of every list item (the indent under ΔΦΠ)
        private const float FirstRowY = 534f;       // centre of the first item
        private const float RowSpacing = 85f;       // centre to centre
        private const float BackY = 955f;           // Back always sits here on submenus (level with the timestamp)
        private const float ValueX = 505f;          // second column: text boxes (sliders and toggles later)
        private const float Margin = 96f;           // safe margin the camcorder corners hug

        private const float ItemSize = 32f;         // list item font size
        private const float ArrowOffset = -26f;     // ▶ centre, from the item's left edge
        private const float ArrowW = 18f, ArrowH = 20f;
        private const float BoxW = 280f, BoxH = 52f;
        private const float CamTextSize = 34f;

        // settings screens
        private const float SettingsSpacing = 75f;  // settings rows sit a little closer than menu items
        private const float TightSpacing = 66f;     // Voice, Video: six rows above Back
        private const float ValueSize = 32f;        // 80%, ON / OFF
        private const float MicValueSize = 40f;     // < Automatic > (VT323 is small for its size, so bigger)
        private const float SliderW = 250f, SliderH = 6f, KnobSize = 20f;
        private const float SliderValueGap = 24f;   // slider end to its value text
        private const float OffX = 72f;             // OFF's left edge, from ON's
        private const float KeysTop = 500f, KeysHeight = 370f; // the scrolling Key Bindings window
        private const float KeyRowSpacing = 62f, KeyLabelSize = 28f;
        private const float KeyX = 640f, KeyBoxW = 230f, KeyBoxH = 44f;
        private const float KeyTextSize = 36f;      // the key's name in its box
        private const float StatusX = 400f, StatusSize = 28f; // the status line, right of Back
        private const float PopupX = 120f, PopupY = 470f, PopupW = 700f, PopupH = 360f; // "are you sure?" box

        private static readonly Color Bone = new Color(0.93f, 0.89f, 0.78f, 1f);
        private static readonly Color BoneDim = new Color(0.93f, 0.89f, 0.78f, 0.65f);
        private static readonly Color Red = new Color(0.8f, 0.27f, 0.2f, 1f);
        private static readonly Color RecRed = new Color(0.9f, 0.12f, 0.12f, 1f);

        private static TMP_FontAsset _brush, _vcr;
        private static Sprite _triangle, _circle, _logo;

        /// <summary>
        /// Replaces the old menu canvas with a fresh one: every screen and button wired to TitleMenu / TitleMenuActions, the
        /// settings screens, the camcorder corners, plus the ambience and an EventSystem. Asks first if this isn't TitleScreen.
        /// </summary>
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
            BuildAmbience();

            // canvas
            (GameObject canvasGo, TitleMenu menu, TitleMenuActions actions) = NewMenuCanvas(CanvasName, 10);
            Undo.RegisterCreatedObjectUndo(canvasGo, "Build Title Menu");
            Transform root = canvasGo.transform;

            // logo: exported at full canvas size, so it simply covers the canvas and lands where it was designed
            var logo = NewUI("Logo", root);
            Place(logo, 0f, 0f, 1920f, 1080f, new Vector2(0f, 1f)); // fixed size from the top-left: never stretched
            var logoImage = logo.gameObject.AddComponent<Image>();
            logoImage.sprite = _logo;
            logoImage.raycastTarget = false;
            if (logoImage.sprite == null) Debug.LogWarning($"[Title Menu] No logo image at {LogoPath}.");

            // screens
            Transform main = NewScreen("Screen - Main", root);
            Transform play = NewScreen("Screen - Play", root);
            Transform mode = NewScreen("Screen - Game Mode", root);
            Transform joinIp = NewScreen("Screen - Join IP", root);
            Transform credits = NewScreen("Screen - Credits", root);
            Transform lobbies = NewScreen("Screen - Lobbies", root);
            Transform settings = NewScreen("Screen - Settings", root);
            Transform audio = NewScreen("Screen - Audio", root);
            Transform voice = NewScreen("Screen - Voice", root);
            Transform controls = NewScreen("Screen - Controls", root);
            Transform keys = NewScreen("Screen - Key Bindings", root);
            Transform video = NewScreen("Screen - Video", root);
            Transform access = NewScreen("Screen - Accessibility", root);
            Transform confirmQuit = ConfirmScreen(root, menu, "Screen - Confirm Quit", "Quit the game?",
                "The game will close.", "Quit", actions.Quit);
            confirmQuit.gameObject.SetActive(false);

            // Main
            var mainItems = new List<Selectable>
            {
                Button(main, "Play", Row(0), b => UnityEventTools.AddObjectPersistentListener(b.onClick, menu.OpenScreen, play.gameObject)),
                Button(main, "Settings", Row(1), b => UnityEventTools.AddObjectPersistentListener(b.onClick, menu.OpenScreen, settings.gameObject)),
                Button(main, "Credits", Row(2), b => UnityEventTools.AddObjectPersistentListener(b.onClick, menu.OpenScreen, credits.gameObject)),
                Button(main, "Quit", Row(3), b => UnityEventTools.AddObjectPersistentListener(b.onClick, menu.OpenScreen, confirmQuit.gameObject)),
            };
            LinkVertically(mainItems);

            // Play
            var playItems = new List<Selectable>
            {
                Button(play, "Host Online", Row(0), b=>
                {
                    UnityEventTools.AddPersistentListener(b.onClick, actions.ChooseOnline);
                    UnityEventTools.AddObjectPersistentListener(b.onClick, menu.OpenScreen, mode.gameObject);

                }),
                Button(play, "Host on Wi-Fi", Row(1), b=>
                {
                    UnityEventTools.AddPersistentListener(b.onClick, actions.ChooseWifi);
                    UnityEventTools.AddObjectPersistentListener(b.onClick, menu.OpenScreen, mode.gameObject);
                }),
                Button(play, "Browse Lobbies", Row(2), b => UnityEventTools.AddObjectPersistentListener(b.onClick, menu.OpenScreen, lobbies.gameObject)),
                Button(play, "Join by IP", Row(3), b => UnityEventTools.AddObjectPersistentListener(b.onClick, menu.OpenScreen, joinIp.gameObject)),
                BackButton(play, menu),
        };
            LinkVertically(playItems);

            // Game Mode: where hosting takes everyone
            var modeItems = new List <Selectable>
            {
                Button(mode, "Tutorial", Row(0), b => UnityEventTools.AddPersistentListener(b.onClick, actions.PlayTutorial)),
                Button(mode, "Forest", Row(1), b => UnityEventTools.AddPersistentListener(b.onClick, actions.PlayForest)),
                Button(mode, "Demo", Row(2), b => UnityEventTools.AddPersistentListener(b.onClick, actions.PlayDemo)),
                BackButton(mode, menu),
            };
            LinkVertically(modeItems);

            // Join by IP
            TMP_InputField field = TextBox(joinIp, "IP Address", Row(0), "192.168.1.24");
            actions.ipField = field;

            BuildLobbyList(menu, actions, lobbies);

            // the status line ("Connecting..."), on the same line as Back, on every screen
            TMP_Text status = Text(root, "Status", StatusX, BackY, 900f, 60f, _vcr, StatusSize, Bone, TextAlignmentOptions.Left);
            actions.statusText = status;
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
                "Donka Phi Pisa  -  CS 180, Team Friendslop\n\n" +
                "(RunEnding fills this in and rolls the full credits when the page opens.)";
            LinkVertically(new List<Selectable> { BackButton(credits, menu) });

            BuildSettings(menu, actions, settings, audio, voice, controls, keys, video, access);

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
            // pinned to the right-hand corners, whatever the screen's shape
            PinRight(rec.rectTransform, Margin, Margin + 20f, top: true);
            PinRight(dot, Margin + 76f, Margin + 20f, top: true);
            PinRight(stamp.rectTransform, Margin, Margin + 20f, top: false);
            cam.recDot = dotImage;
            cam.timestamp = stamp;

            menu.firstScreen = main.gameObject;
            play.gameObject.SetActive(false);
            joinIp.gameObject.SetActive(false);
            credits.gameObject.SetActive(false);
            lobbies.gameObject.SetActive(false);
            foreach (Transform screen in new[] { settings, audio, voice, controls, keys, video })
                screen.gameObject.SetActive(false);

            Selection.activeGameObject = canvasGo;
            EditorSceneManager.MarkSceneDirty(canvasGo.scene);
            Debug.Log("[Title Menu] Built. Press Play to try it, then save the scene (Ctrl+S).");
        }

        private static float Row(int index) => FirstRowY + index * RowSpacing;

        /// <summary>Anchors a rect to the canvas's right edge: x from the right, y from the top (or bottom).</summary>
        private static void PinRight(RectTransform rt, float fromRight, float fromEdge, bool top)
        {
            Vector2 anchor = new Vector2(1f, top ? 1f : 0f);
            rt.anchorMin = rt.anchorMax = anchor;
            rt.anchoredPosition = new Vector2(-fromRight, top ? -fromEdge : fromEdge);
        }

        /// <summary>
        /// The horror ambience: a plain looping Audio Source that starts at 0:00 when the title screen opens and
        /// replays from the start when it ends (the file's own fade-in hides the seam). Every menu page is in this
        /// scene, so it keeps playing between them.
        /// </summary>
        private static void BuildAmbience()
        {
            GameObject old = GameObject.Find(AmbienceName);
            if (old != null) Undo.DestroyObjectImmediate(old);

            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(AmbiencePath);
            if (clip == null)
            {
                Debug.LogWarning($"[Title Menu] No ambience at {AmbiencePath}.");
                return;
            }

            var go = new GameObject(AmbienceName);
            Undo.RegisterCreatedObjectUndo(go, "Build Title Menu");
            var source = go.AddComponent<AudioSource>();
            source.clip = clip;
            source.loop = true;
            source.playOnAwake = true;
            source.volume = AmbienceVolume;
            source.spatialBlend = 0f; // 2D: same volume wherever the camera is
        }

        // ---------------- in-game pause menu ----------------

        private const string PausePrefabPath = "Assets/SourceFiles/Resources/UI/Pause Menu.prefab";

        /// <summary>
        /// Tools > Donka Phi Pisa > Title Screen > Build Pause Menu: the Esc menu for in a game, in the title's style
        /// (Resume, Settings with the same screens as the title, Leave / End Game and Quit, each confirmed), over a
        /// darkened game. Saved as Resources/UI/Pause Menu, which PauseMenu shows instead of its wooden board.
        /// Rebuild it whenever the title's settings screens change.
        /// </summary>
        [MenuItem("Tools/Donka Phi Pisa/Title Screen/Build Pause Menu", priority = 43)]
        public static void BuildPause()
        {
            if (Application.isPlaying)
            {
                Debug.LogWarning("[Pause Menu] Leave Play mode first.");
                return;
            }
            PrepareAssets();

            (GameObject canvasGo, TitleMenu menu, TitleMenuActions actions) = NewMenuCanvas("Pause Menu", 100);
            Transform root = canvasGo.transform;
            try
            {
                // the game stays visible behind a dark veil (multiplayer can't really pause)
                RectTransform veil = NewUI("Veil", root);
                Stretch(veil);
                veil.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.6f);

                TMP_Text title = Text(root, "Paused", ListX - 10f, 300f, 1000f, 150f, _brush, 120f, Bone, TextAlignmentOptions.Left);
                title.text = "PAUSED";

                Transform main = NewScreen("Screen - Pause", root);
                Transform settings = NewScreen("Screen - Settings", root);
                Transform audio = NewScreen("Screen - Audio", root);
                Transform voice = NewScreen("Screen - Voice", root);
                Transform controls = NewScreen("Screen - Controls", root);
                Transform keys = NewScreen("Screen - Key Bindings", root);
                Transform video = NewScreen("Screen - Video", root);
                Transform access = NewScreen("Screen - Accessibility", root);
                Transform confirmLeave = ConfirmScreen(root, menu, "Screen - Confirm Leave", "Leave the game?",
                    "You'll go back to the title screen.", "Leave", actions.LeaveGame);
                Transform confirmQuit = ConfirmScreen(root, menu, "Screen - Confirm Quit", "Quit the game?",
                    "The game closes. If you're hosting, it ends for everyone.", "Quit", actions.Quit);

                Button leave = Button(main, "Leave Game", Row(2), b => UnityEventTools.AddObjectPersistentListener(b.onClick, menu.OpenScreen, confirmLeave.gameObject));
                LinkVertically(new List<Selectable>
                {
                    Button(main, "Resume", Row(0), b => UnityEventTools.AddPersistentListener(b.onClick, actions.Resume)),
                    Button(main, "Settings", Row(1), b => UnityEventTools.AddObjectPersistentListener(b.onClick, menu.OpenScreen, settings.gameObject)),
                    leave,
                    Button(main, "Quit", Row(3), b => UnityEventTools.AddObjectPersistentListener(b.onClick, menu.OpenScreen, confirmQuit.gameObject)),
                });

                BuildSettings(menu, actions, settings, audio, voice, controls, keys, video, access);

                var pause = canvasGo.AddComponent<TitlePauseMenu>();
                pause.menu = menu;
                pause.leaveLabel = leave.GetComponent<TitleMenuItem>().label;
                pause.leaveQuestion = confirmLeave.Find("Question").GetComponent<TMP_Text>();
                pause.leaveDetail = confirmLeave.Find("Detail").GetComponent<TMP_Text>();

                menu.firstScreen = main.gameObject;
                foreach (Transform screen in new[] { settings, audio, voice, controls, keys, video, confirmLeave, confirmQuit })
                    screen.gameObject.SetActive(false);

                string folder = Path.GetDirectoryName(PausePrefabPath).Replace('\\', '/');
                if (!AssetDatabase.IsValidFolder(folder))
                    AssetDatabase.CreateFolder(Path.GetDirectoryName(folder).Replace('\\', '/'), Path.GetFileName(folder));
                PrefabUtility.SaveAsPrefabAsset(canvasGo, PausePrefabPath);
                Debug.Log($"[Pause Menu] Built {PausePrefabPath}. Host a game and press Esc to try it.");
            }
            finally
            {
                Object.DestroyImmediate(canvasGo);
            }
        }

        /// <summary>A 1920x1080-scaled overlay canvas with the menu, its actions and its sounds.</summary>
        private static (GameObject canvas, TitleMenu menu, TitleMenuActions actions) NewMenuCanvas(string name, int order)
        {
            var canvasGo = new GameObject(name, typeof(RectTransform));
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = order;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f; // always 1080 tall; wider or narrower screens just get more or less width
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
            return (canvasGo, menu, actions);
        }

        // ---------------- items ----------------

        /// <summary>A list item in the menu's style (label, hidden ▶, invisible hit area); <paramref name="wire"/> hooks up its click.</summary>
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

        /// <summary>A labelled text box (used for Join by IP's address): outlined box, placeholder, up to 21 characters.</summary>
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

        /// <summary>The red ▶ left of an item, hidden until the item is selected (TitleMenuItem shows it).</summary>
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

        /// <summary>Up / down (keys or gamepad) moves through the items in order, wrapping round at both ends; left / right do nothing.</summary>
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

        // ---------------- Browse Lobbies ----------------

        /// <summary>A scrolling list (filled at runtime by TitleLobbyList from a hidden row template) and Back.</summary>
        private static void BuildLobbyList(TitleMenu menu, TitleMenuActions actions, Transform lobbies)
        {
            RectTransform window = NewUI("Lobby List", lobbies);
            Place(window, 0f, KeysTop, 1100f, KeysHeight, new Vector2(0f, 1f));
            window.gameObject.AddComponent<RectMask2D>();
            RectTransform content = NewUI("Content", window);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = new Vector2(0f, KeysHeight);
            window.gameObject.AddComponent<TitleScrollFollow>().content = content;

            Button template = Button(content, "Lobby", 34f, b => { });
            template.gameObject.name = "Lobby Row (template)";
            template.gameObject.SetActive(false);

            TMP_Text empty = Text(lobbies, "Nothing Found", ListX, FirstRowY, 1000f, 60f, _vcr, StatusSize, BoneDim, TextAlignmentOptions.Left);
            empty.text = "Searching for games...";

            Button back = BackButton(lobbies, menu);
            LinkVertically(new List<Selectable> { back });

            var list = lobbies.gameObject.AddComponent<TitleLobbyList>();
            list.actions = actions;
            list.rowTemplate = template;
            list.content = content;
            list.emptyText = empty;
            list.backButton = back;
            list.rowSpacing = KeyRowSpacing;
            list.firstRowY = 34f;
        }

        // ---------------- settings ----------------

        private static float SettingsRow(int index, float spacing = SettingsSpacing) => FirstRowY + index * spacing;

        /// <summary>
        /// Fills the Settings screens (Audio, Voice, Controls, Key Bindings, Video, Accessibility) and each one's reset popup.
        /// Shared by the title menu and the pause menu so both always match.
        /// </summary>
        private static void BuildSettings(TitleMenu menu, TitleMenuActions actions, Transform settings, Transform audio,
            Transform voice, Transform controls, Transform keys, Transform video, Transform access)
        {
            System.Action<Button> Open(Transform screen) =>
                b => UnityEventTools.AddObjectPersistentListener(b.onClick, menu.OpenScreen, screen.gameObject);

            Transform root = settings.parent;
            Transform confirmAudio = ConfirmScreen(root, menu, "Screen - Confirm Audio", "Reset audio?",
                "Master and Ambience volume go back to their defaults.", "Reset", actions.ResetAudio);
            Transform confirmVoice = ConfirmScreen(root, menu, "Screen - Confirm Voice", "Reset voice?",
                "Voice chat, mic volume and sensitivity go back to their defaults, the microphone to Automatic and Push to Talk to off.",
                "Reset", actions.ResetVoice);
            Transform confirmControls = ConfirmScreen(root, menu, "Screen - Confirm Controls", "Reset controls?",
                "Mouse sensitivity and Invert Mouse Y go back to their defaults. Key bindings aren't changed.",
                "Reset", actions.ResetControls);
            Transform confirmKeys = ConfirmScreen(root, menu, "Screen - Confirm Keys", "Reset all keys?",
                "Every key binding goes back to its default.", "Reset", actions.ResetKeys);
            Transform confirmVideo = ConfirmScreen(root, menu, "Screen - Confirm Video", "Reset video?",
                "Field of view, brightness and head bob go back to their defaults, Fullscreen to on and Ping / FPS to off.",
                "Reset", actions.ResetVideo);
            Transform confirmAccess = ConfirmScreen(root, menu, "Screen - Confirm Accessibility", "Reset accessibility?",
                "Colorblind Mode and Reduce Flashing go back to off.", "Reset", actions.ResetAccessibility);
            foreach (Transform confirm in new[] { confirmAudio, confirmVoice, confirmControls, confirmKeys, confirmVideo, confirmAccess })
                confirm.gameObject.SetActive(false);

            LinkVertically(new List<Selectable>
            {
                Button(settings, "Audio", SettingsRow(0), Open(audio)),
                Button(settings, "Voice", SettingsRow(1), Open(voice)),
                Button(settings, "Controls", SettingsRow(2), Open(controls)),
                Button(settings, "Video", SettingsRow(3), Open(video)),
                Button(settings, "Accessibility", SettingsRow(4), Open(access)),
                BackButton(settings, menu),
            });

            LinkVertically(new List<Selectable>
            {
                SliderRow(audio, "Master Volume", SettingsRow(0), TitleSliderSetting.MasterVolume),
                SliderRow(audio, "Ambience Volume", SettingsRow(1), TitleSliderSetting.AmbienceVolume),
                SliderRow(audio, "Voice Lines", SettingsRow(2), TitleSliderSetting.VoiceLinesVolume), // emotes, frat brothers
                Button(audio, "Test Speakers", SettingsRow(3), b => UnityEventTools.AddPersistentListener(b.onClick, actions.TestSpeakers)),
                Button(audio, "Reset to Defaults", SettingsRow(4), Open(confirmAudio)),
                BackButton(audio, menu),
            });

            LinkVertically(new List<Selectable>
            {
                SliderRow(voice, "Voice Chat Vol.", SettingsRow(0, TightSpacing), TitleSliderSetting.VoiceVolume),
                SliderRow(voice, "Mic Volume", SettingsRow(1, TightSpacing), TitleSliderSetting.MicVolume),
                SliderRow(voice, "Mic Sensitivity", SettingsRow(2, TightSpacing), TitleSliderSetting.MicSensitivity),
                ChoiceRow(voice, "Microphone", SettingsRow(3, TightSpacing), TitleChoiceSetting.Microphone),
                ChoiceRow(voice, "Push to Talk", SettingsRow(4, TightSpacing), TitleChoiceSetting.PushToTalk),
                Button(voice, "Reset to Defaults", SettingsRow(5, TightSpacing), Open(confirmVoice)),
                BackButton(voice, menu),
            });

            LinkVertically(new List<Selectable>
            {
                SliderRow(controls, "Mouse Sensitivity", SettingsRow(0), TitleSliderSetting.MouseSensitivity),
                ChoiceRow(controls, "Invert Mouse Y", SettingsRow(1), TitleChoiceSetting.InvertY),
                Button(controls, "Key Bindings", SettingsRow(2), Open(keys)),
                Button(controls, "Reset to Defaults", SettingsRow(3), Open(confirmControls)),
                BackButton(controls, menu),
            });

            LinkVertically(new List<Selectable>
            {
                SliderRow(video, "Field of View", SettingsRow(0, TightSpacing), TitleSliderSetting.FieldOfView),
                SliderRow(video, "Brightness", SettingsRow(1, TightSpacing), TitleSliderSetting.Brightness),
                SliderRow(video, "Head Bob", SettingsRow(2, TightSpacing), TitleSliderSetting.HeadBob),
                ChoiceRow(video, "Fullscreen", SettingsRow(3, TightSpacing), TitleChoiceSetting.Fullscreen),
                ChoiceRow(video, "Ping / FPS", SettingsRow(4, TightSpacing), TitleChoiceSetting.ShowStats),
                Button(video, "Reset to Defaults", SettingsRow(5, TightSpacing), Open(confirmVideo)),
                BackButton(video, menu),
            });

            LinkVertically(new List<Selectable>
            {
                ChoiceRow(access, "Colorblind Mode", SettingsRow(0), TitleChoiceSetting.Colorblind),
                ChoiceRow(access, "Reduce Flashing", SettingsRow(1), TitleChoiceSetting.ReduceFlashing),
                Button(access, "Reset to Defaults", SettingsRow(2), Open(confirmAccess)),
                BackButton(access, menu),
            });

            // Key Bindings: a scrolling window, since 14 keys don't fit under the logo
            RectTransform window = NewUI("Key List", keys);
            Place(window, 0f, KeysTop, 1100f, KeysHeight, new Vector2(0f, 1f));
            window.gameObject.AddComponent<RectMask2D>();
            RectTransform content = NewUI("Content", window);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;

            var keyItems = new List<Selectable>();
            int row = 0;
            foreach (GameAction action in Keybinds.All)
                keyItems.Add(KeyRow(content, action, 34f + row++ * KeyRowSpacing));
            keyItems.Add(Button(content, "Reset Keys", 34f + row++ * KeyRowSpacing, Open(confirmKeys)));
            content.sizeDelta = new Vector2(0f, row * KeyRowSpacing + 20f);
            window.gameObject.AddComponent<TitleScrollFollow>().content = content;

            keyItems.Add(BackButton(keys, menu));
            LinkVertically(keyItems);
        }

        /// <summary>
        /// An "are you sure?" popup in the menu's style: a framed dark box over the list column with a question, a line
        /// explaining what happens, and Cancel (selected first, so Enter by accident does nothing) / the action.
        /// Opened like any screen, so Esc or Cancel goes back.
        /// </summary>
        private static Transform ConfirmScreen(Transform root, TitleMenu menu, string name, string question, string detail,
            string confirmText, UnityAction confirm)
        {
            Transform screen = NewScreen(name, root);

            RectTransform panel = NewUI("Panel", screen);
            Place(panel, PopupX, PopupY, PopupW, PopupH, new Vector2(0f, 1f));
            var dim = panel.gameObject.AddComponent<Image>();
            dim.color = new Color(0f, 0f, 0f, 0.75f);
            dim.raycastTarget = false;
            Frame(panel, Bone, 2f);

            TMP_Text title = Text(screen, "Question", ListX, PopupY + 50f, PopupW - 60f, 60f, _brush, ItemSize, Red, TextAlignmentOptions.Left);
            title.text = question;
            TMP_Text note = Text(screen, "Detail", ListX, PopupY + 112f, PopupW - 70f, 70f, _vcr, 26f, Bone, TextAlignmentOptions.TopLeft);
            note.rectTransform.pivot = new Vector2(0f, 1f);
            note.rectTransform.anchoredPosition = new Vector2(ListX, -(PopupY + 88f));
            note.textWrappingMode = TextWrappingModes.Normal;
            note.text = detail;

            Button cancel = Button(screen, "Cancel", PopupY + 200f, b => UnityEventTools.AddPersistentListener(b.onClick, menu.Back));
            cancel.GetComponent<TitleMenuItem>().isBack = true;
            Button yes = Button(screen, confirmText, PopupY + 200f + RowSpacing * 0.8f, b =>
            {
                UnityEventTools.AddPersistentListener(b.onClick, confirm);
                UnityEventTools.AddPersistentListener(b.onClick, menu.Back);
            });
            LinkVertically(new List<Selectable> { cancel, yes });
            return screen;
        }

        /// <summary>A thin outline drawn as four bars, so the inside stays see-through.</summary>
        private static void Frame(RectTransform box, Color color, float thickness)
        {
            void Edge(string edgeName, Vector2 min, Vector2 max, Vector2 size)
            {
                RectTransform edge = NewUI(edgeName, box);
                edge.anchorMin = min;
                edge.anchorMax = max;
                edge.pivot = new Vector2(0.5f, 0.5f);
                edge.anchoredPosition = Vector2.zero;
                edge.sizeDelta = size;
                var image = edge.gameObject.AddComponent<Image>();
                image.color = color;
                image.raycastTarget = false;
            }

            Edge("Top", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, thickness * 2f));
            Edge("Bottom", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, thickness * 2f));
            Edge("Left", new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(thickness * 2f, 0f));
            Edge("Right", new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(thickness * 2f, 0f));
        }

        /// <summary>A row's label (and its arrow) in the list column; hovering it selects the row's control.</summary>
        private static (TMP_Text label, Graphic arrow) RowLabel(Transform parent, string text, float y, float size)
        {
            RectTransform row = NewUI(text, parent);
            Place(row, ListX, y, 330f, 60f, new Vector2(0f, 0.5f));
            var hitArea = row.gameObject.AddComponent<Image>();
            hitArea.color = new Color(0f, 0f, 0f, 0f);
            row.gameObject.AddComponent<TitleMenuRowHover>();
            TMP_Text label = Text(row, "Label", 0f, 0f, 0f, 0f, _brush, size, BoneDim, TextAlignmentOptions.Left);
            Stretch(label.rectTransform);
            label.text = text;
            return (label, Arrow(row));
        }

        /// <summary>Gives a settings control the menu item look (its row's label and ▶), and makes hovering the label select it.</summary>
        private static void Look(Selectable control, TMP_Text label, Graphic arrow, bool silentPress = false)
        {
            var look = control.gameObject.AddComponent<TitleMenuItem>();
            look.label = label;
            look.arrow = arrow;
            look.silentPress = silentPress;
            label.transform.parent.GetComponent<TitleMenuRowHover>().target = control;
        }

        /// <summary>A thin full-width bar across the middle of a slider (its track, or the area the fill grows in).</summary>
        private static Image Bar(string name, Transform parent, Color color)
        {
            RectTransform bar = NewUI(name, parent);
            bar.anchorMin = new Vector2(0f, 0.5f);
            bar.anchorMax = new Vector2(1f, 0.5f);
            bar.sizeDelta = new Vector2(0f, SliderH);
            var image = bar.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        /// <summary>A settings row with a slider (red fill, round knob) and its value text, tied to a setting by TitleSettingSlider.</summary>
        private static Slider SliderRow(Transform screen, string labelText, float y, TitleSliderSetting setting)
        {
            (TMP_Text label, Graphic arrow) = RowLabel(screen, labelText, y, ItemSize);

            RectTransform root = NewUI(labelText + " Slider", screen);
            Place(root, ValueX, y, SliderW, 30f, new Vector2(0f, 0.5f));
            var hitArea = root.gameObject.AddComponent<Image>();
            hitArea.color = new Color(0f, 0f, 0f, 0f); // click or drag anywhere along it

            Bar("Track", root, new Color(1f, 1f, 1f, 0.5f));
            Image fillArea = Bar("Fill Area", root, Color.clear);
            fillArea.enabled = false;
            RectTransform fill = NewUI("Fill", fillArea.transform);
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = new Vector2(0f, 1f);
            fill.sizeDelta = Vector2.zero;
            var fillImage = fill.gameObject.AddComponent<Image>();
            fillImage.color = Red;
            fillImage.raycastTarget = false;

            // the slider stretches the knob to its area's full height, so the area is exactly knob-tall (keeps it round)
            RectTransform handleArea = NewUI("Handle Area", root);
            handleArea.anchorMin = new Vector2(0f, 0.5f);
            handleArea.anchorMax = new Vector2(1f, 0.5f);
            handleArea.sizeDelta = new Vector2(0f, KnobSize);
            RectTransform knob = NewUI("Knob", handleArea);
            knob.anchorMin = new Vector2(0f, 0f);
            knob.anchorMax = new Vector2(0f, 1f);
            knob.sizeDelta = new Vector2(KnobSize, 0f);
            var knobImage = knob.gameObject.AddComponent<Image>();
            knobImage.sprite = _circle;
            knobImage.color = Bone;
            knobImage.raycastTarget = false;

            var slider = root.gameObject.AddComponent<Slider>();
            slider.direction = Slider.Direction.LeftToRight;
            slider.fillRect = fill;
            slider.handleRect = knob;
            slider.targetGraphic = knobImage;
            slider.transition = Selectable.Transition.None;

            TMP_Text value = Text(screen, labelText + " Value", ValueX + SliderW + SliderValueGap, y, 180f, 60f, _brush, ValueSize, Bone, TextAlignmentOptions.Left);
            var binding = root.gameObject.AddComponent<TitleSettingSlider>();
            binding.setting = setting;
            binding.valueText = value;

            Look(slider, label, arrow, silentPress: true);
            return slider;
        }

        /// <summary>
        /// A settings row with a <see cref="TitleSettingChoice"/>: ON / OFF with an underline, or a "&lt; value &gt;" text for the
        /// Microphone and Colorblind Mode rows.
        /// </summary>
        private static TitleSettingChoice ChoiceRow(Transform screen, string labelText, float y, TitleChoiceSetting setting)
        {
            (TMP_Text label, Graphic arrow) = RowLabel(screen, labelText, y, ItemSize);

            bool mic = setting == TitleChoiceSetting.Microphone || setting == TitleChoiceSetting.Colorblind; // "< value >" rows
            RectTransform box = NewUI(labelText + " Choice", screen);
            Place(box, ValueX, y, mic ? 440f : 200f, 60f, new Vector2(0f, 0.5f));
            var hitArea = box.gameObject.AddComponent<Image>();
            hitArea.color = new Color(0f, 0f, 0f, 0f);

            var choice = box.gameObject.AddComponent<TitleSettingChoice>();
            choice.setting = setting;
            choice.targetGraphic = hitArea;
            choice.transition = Selectable.Transition.None;

            if (mic)
            {
                choice.valueText = Text(box, "Value", 0f, 30f, 440f, 60f, _vcr, MicValueSize, Bone, TextAlignmentOptions.Left);
            }
            else
            {
                TMP_Text on = Text(box, "ON", 0f, 30f, 70f, 60f, _brush, ValueSize, Bone, TextAlignmentOptions.Left);
                on.text = "ON";
                TMP_Text off = Text(box, "OFF", OffX, 30f, 90f, 60f, _brush, ValueSize, Bone, TextAlignmentOptions.Left);
                off.text = "OFF";
                RectTransform line = NewUI("Underline", box);
                Place(line, 0f, 50f, 48f, 3f, new Vector2(0f, 0.5f));
                var lineImage = line.gameObject.AddComponent<Image>();
                lineImage.color = Red;
                lineImage.raycastTarget = false;
                choice.onText = on;
                choice.offText = off;
                choice.underline = lineImage;
            }

            Look(choice, label, arrow);
            return choice;
        }

        /// <summary>A Key Bindings row: the action's name and a boxed key that Enter or a click rebinds (<see cref="TitleKeybindRow"/>).</summary>
        private static TitleKeybindRow KeyRow(Transform content, GameAction action, float y)
        {
            (TMP_Text label, Graphic arrow) = RowLabel(content, Keybinds.Label(action), y, KeyLabelSize);

            RectTransform box = NewUI(Keybinds.Label(action) + " Key", content);
            Place(box, KeyX, y, KeyBoxW, KeyBoxH, new Vector2(0f, 0.5f));
            var outline = box.gameObject.AddComponent<Image>();
            outline.color = Bone;
            RectTransform inside = NewUI("Inside", box);
            Stretch(inside, 2f);
            var insideImage = inside.gameObject.AddComponent<Image>();
            insideImage.color = new Color(0f, 0f, 0f, 0.5f);
            insideImage.raycastTarget = false;
            TMP_Text keyText = Text(box, "Key", 0f, 0f, 0f, 0f, _vcr, KeyTextSize, Color.white, TextAlignmentOptions.Center);
            Stretch(keyText.rectTransform, 6f, 0f);

            var row = box.gameObject.AddComponent<TitleKeybindRow>();
            row.action = action;
            row.keyText = keyText;
            row.targetGraphic = outline;
            row.transition = Selectable.Transition.None;

            Look(row, label, arrow);
            return row;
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

        /// <summary>Fills the parent, minus an inset on each side (insetY defaults to the same as insetX).</summary>
        private static void Stretch(RectTransform rt, float insetX = 0f, float insetY = -1f)
        {
            if (insetY < 0f) insetY = insetX;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(insetX, insetY);
            rt.offsetMax = new Vector2(-insetX, -insetY);
        }

        /// <summary>A single-line, non-clickable TextMeshPro text placed by mockup coordinates (pivot on its left middle).</summary>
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

        /// <summary>Adds an EventSystem (for the right input system) if the scene has none, so the menu gets clicks and keys.</summary>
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

        /// <summary>Loads or makes everything the menus draw with: both font assets (with fallbacks), the ▶ and ● sprites and the logo.</summary>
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

        /// <summary>The TextMeshPro font asset for a font file, made the first time; TMP's default font if the file is missing.</summary>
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

        /// <summary>A small white sprite of a shape, drawn with smooth edges and saved as a PNG the first time, then reused.</summary>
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
