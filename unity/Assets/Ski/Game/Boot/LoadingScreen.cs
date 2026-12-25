using UnityEngine;
using UnityEngine.UIElements;

namespace Ski.Game
{
    /// <summary>
    /// What is on the screen while the mountain is built (several seconds, longer on a phone): the name and a line that
    /// moves, over the sky's colour, so a launch never looks hung. It takes itself away when the game is ready, and
    /// says so when the mountain could not be built. (The web page writes "Loading slope…" in its status line.)
    /// </summary>
    public sealed class LoadingScreen : MonoBehaviour
    {
        SkiGame game;
        Label status;
        PanelSettings panel;
        int dots = -1;
        static readonly string[] Lines = { "Loading the mountain", "Loading the mountain.", "Loading the mountain..", "Loading the mountain..." };

        public static LoadingScreen Show(SkiGame game)
        {
            var screen = new GameObject("Loading").AddComponent<LoadingScreen>();
            screen.game = game;
            return screen;
        }

        void Awake()
        {
            var document = gameObject.AddComponent<UIDocument>();
            panel = SkiHud.Panel();
            panel.sortingOrder = 100; // over the HUD's panel
            document.panelSettings = panel;
            var root = document.rootVisualElement;
            if (MobileTier.Phone)
            {
                Painted(root);
                return;
            }
            root.style.position = Position.Absolute;
            root.style.left = root.style.right = root.style.top = root.style.bottom = 0;
            root.style.backgroundColor = (Color)new Color32(0xce, 0xdd, 0xef, 0xff);
            root.style.alignItems = Align.Center;
            root.style.justifyContent = Justify.Center;
            Line(root, "YARDSALE", 72, FontStyle.Bold);
            status = Line(root, Lines[0], 24, FontStyle.Normal);
        }

        /// <summary>The phone's: the title's map and logo, so the menu comes up over the same picture.</summary>
        void Painted(VisualElement root)
        {
            SkiHud.ScaleForPhone(panel);
            root.styleSheets.Add(Resources.Load<StyleSheet>("UI/Yardsale"));
            SkiHud.Font(root);
            root.AddToClassList("fill");
            var paint = new Paintwork(SkiPrefs.LoadSigns());
            var map = new VisualElement();
            map.AddToClassList("fill");
            paint.Map(map, "title");
            root.Add(map);
            var screen = new VisualElement();
            screen.AddToClassList("screen");
            var unit = panel.scale;
            screen.style.paddingTop = MobileTier.Insets.top / unit + 10;
            screen.style.paddingBottom = MobileTier.Insets.bottom / unit + 60;
            root.Add(screen);
            var logo = paint.Logo();
            float w = Screen.width / unit, sky = Screen.height / unit * .30f - MobileTier.Insets.top / unit - 10;
            MenuView.FitLogo(logo, Mathf.Min((w * .88f), sky * 1.6f));
            screen.Add(logo);
            var gap = new VisualElement();
            gap.AddToClassList("grow");
            screen.Add(gap);
            var plate = new VisualElement();
            plate.AddToClassList("loading-plate");
            paint.Plate(plate);
            paint.Print(plate);
            status = new Label(Lines[0]);
            status.AddToClassList("say");
            paint.Ink(status, p => p.OnPlate);
            plate.Add(status);
            screen.Add(plate);
        }

        static Label Line(VisualElement root, string text, float size, FontStyle style)
        {
            var label = new Label(text);
            label.style.color = (Color)new Color32(0x1a, 0x21, 0x48, 0xff);
            label.style.fontSize = size;
            label.style.unityFontStyleAndWeight = style;
            label.style.whiteSpace = WhiteSpace.Normal; // the failure line is wider than an upright phone
            label.style.unityTextAlign = TextAnchor.MiddleCenter;
            root.Add(label);
            return label;
        }

        void Update()
        {
            if (game == null || game.Ready)
            {
                Destroy(gameObject);
                return;
            }
            if (game.Mountain?.Core?.Failure != null)
            {
                status.text = "The mountain could not be loaded. Please close the game and open it again.";
                enabled = false;
                return;
            }
            var now = (int)(Time.unscaledTime * 2) % Lines.Length;
            if (now == dots) return;
            dots = now;
            status.text = Lines[now];
        }

        void OnDestroy() => Destroy(panel);
    }
}
