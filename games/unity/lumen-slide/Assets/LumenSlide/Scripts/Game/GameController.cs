// Lumen Slide — игровой слой для Unity: поле, ввод (свайпы), анимации, интерфейс, демо-режим.
// Игра запускается сама в любой сцене (RuntimeInitializeOnLoadMethod), настраивать сцену не нужно.
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using LumenSlide.Core;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace LumenSlide.Game
{
    public class GameController : MonoBehaviour
    {
        // ---------- Настройки ----------
        const float SlideCellsPerSecond = 16f;
        const float AttractDelay = 3f;          // через сколько секунд бездействия на титуле запускается демо
        const float DemoMoveDelay = 0.45f;
        const float SwipeThresholdScreen = 0.05f; // доля высоты экрана

        static readonly Color BgColor = new Color(0.04f, 0.06f, 0.13f);
        static readonly Color WallColor = new Color(0.15f, 0.19f, 0.33f);
        static readonly Color IceColor = new Color(0.55f, 0.8f, 1f, 0.2f);
        static readonly Color SnowColor = new Color(0.92f, 0.95f, 1f, 0.95f);
        static readonly Color CrackedColor = new Color(0.62f, 0.85f, 1f, 0.42f);
        static readonly Color SparkColor = new Color(1f, 0.85f, 0.35f);
        static readonly Color ExitClosed = new Color(1f, 1f, 1f, 0.25f);
        static readonly Color ExitOpen = new Color(0.45f, 1f, 0.85f);
        static readonly Color FireflyColor = new Color(0.9f, 1f, 0.55f);

        enum Mode { Title, Playing, Animating, LevelDone, Finished }

        static GameController instance;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (instance != null) return;
            new GameObject("Lumen Slide").AddComponent<GameController>();
        }

        List<Level> levels;
        int levelIndex;
        Level level;
        GameState state;
        int par;
        int moves;
        readonly Stack<GameState> history = new Stack<GameState>();
        Mode mode = Mode.Title;
        float modeTime;
        bool demo;
        bool demoMistakeDone;
        float demoTimer;
        int lastStars;
        string toast = "";
        float toastTime;

        Camera cam;
        Transform board;
        Transform firefly;
        SpriteRenderer fireflyGlow;
        SpriteRenderer exitRing;
        SpriteRenderer exitGlow;
        readonly Dictionary<int, Transform> sparkViews = new Dictionary<int, Transform>();
        readonly Dictionary<int, GameObject> crackedViews = new Dictionary<int, GameObject>();

        bool pressing;
        Vector2 pressPos;

        void Awake()
        {
            if (instance != null && instance != this) { Destroy(gameObject); return; }
            instance = this;
            Application.targetFrameRate = 60;
            levels = Levels.All();
            SetupCamera();
            levelIndex = Mathf.Clamp(PlayerPrefs.GetInt("lumen_level", 0), 0, levels.Count - 1);
            LoadLevel(levelIndex);
            SetMode(Mode.Title);
        }

        // ---------- Камера и поле ----------
        void SetupCamera()
        {
            cam = Camera.main;
            if (cam == null)
            {
                var go = new GameObject("Main Camera");
                go.tag = "MainCamera";
                cam = go.AddComponent<Camera>();
            }
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = BgColor;
            cam.transform.position = new Vector3(0f, 0f, -10f);
            cam.transform.rotation = Quaternion.identity;
        }

        void FitCamera()
        {
            float aspect = Mathf.Max(0.3f, (float)Screen.width / Mathf.Max(1, Screen.height));
            float byHeight = (level.H + 4f) * 0.5f;           // запас сверху и снизу под интерфейс
            float byWidth = (level.W + 1f) * 0.5f / aspect;
            cam.orthographicSize = Mathf.Max(byHeight, byWidth);
        }

        Vector3 CellPos(P p)
        {
            return new Vector3(p.X - (level.W - 1) * 0.5f, -(p.Y - (level.H - 1) * 0.5f), 0f);
        }

        void LoadLevel(int index)
        {
            levelIndex = index;
            level = levels[index];
            state = GameState.Initial(level);
            history.Clear();
            moves = 0;
            demoMistakeDone = false;
            var sol = Solver.Solve(level, state);
            par = sol != null ? sol.Count : 0;
            BuildBoard();
            ApplyState(state);
            FitCamera();
        }

        void BuildBoard()
        {
            if (board != null) Destroy(board.gameObject);
            board = new GameObject("Board").transform;
            sparkViews.Clear();
            crackedViews.Clear();
            exitRing = null;
            exitGlow = null;

            for (int y = 0; y < level.H; y++)
            {
                for (int x = 0; x < level.W; x++)
                {
                    var p = new P(x, y);
                    var pos = CellPos(p);
                    switch (level.BaseCell(x, y))
                    {
                        case Cell.Wall:
                            SpriteFactory.Add(board, "Wall", SpriteFactory.Square, WallColor, pos, 0.96f, 0);
                            break;
                        case Cell.Floor:
                            SpriteFactory.Add(board, "Ice", SpriteFactory.Square, IceColor, pos, 0.92f, 0);
                            break;
                        case Cell.Snow:
                            SpriteFactory.Add(board, "Ice", SpriteFactory.Square, IceColor, pos, 0.92f, 0);
                            SpriteFactory.Add(board, "Snow", SpriteFactory.Circle, SnowColor, pos, 0.78f, 1);
                            break;
                        case Cell.Cracked:
                        {
                            var tile = SpriteFactory.Add(board, "Cracked", SpriteFactory.Square, CrackedColor, pos, 0.92f, 0);
                            SpriteFactory.Add(tile.transform, "Crack", SpriteFactory.Crack, new Color(1f, 1f, 1f, 0.8f), Vector3.zero, 1f, 1);
                            crackedViews[level.CrackedIndex(p)] = tile.gameObject;
                            break;
                        }
                        case Cell.Exit:
                            SpriteFactory.Add(board, "Ice", SpriteFactory.Square, IceColor, pos, 0.92f, 0);
                            exitGlow = SpriteFactory.Add(board, "ExitGlow", SpriteFactory.Glow, ExitOpen, pos, 1.8f, 1);
                            exitRing = SpriteFactory.Add(board, "Exit", SpriteFactory.Ring, ExitClosed, pos, 0.8f, 2);
                            break;
                        case Cell.Hole:
                            break;
                    }
                }
            }

            for (int i = 0; i < level.Sparks.Count; i++)
            {
                var pos = CellPos(level.Sparks[i]);
                var root = new GameObject("Spark").transform;
                root.SetParent(board, false);
                root.localPosition = pos;
                SpriteFactory.Add(root, "Glow", SpriteFactory.Glow, SparkColor, Vector3.zero, 1.2f, 3);
                SpriteFactory.Add(root, "Core", SpriteFactory.Circle, SparkColor, Vector3.zero, 0.3f, 4);
                sparkViews[i] = root;
            }

            firefly = new GameObject("Firefly").transform;
            firefly.SetParent(board, false);
            fireflyGlow = SpriteFactory.Add(firefly, "Glow", SpriteFactory.Glow, FireflyColor, Vector3.zero, 2.2f, 5);
            SpriteFactory.Add(firefly, "Core", SpriteFactory.Circle, Color.white, Vector3.zero, 0.42f, 6);
            SpriteFactory.Add(firefly, "Body", SpriteFactory.Circle, FireflyColor, Vector3.zero, 0.3f, 7);
        }

        void ApplyState(GameState s)
        {
            state = s;
            firefly.localPosition = CellPos(s.Pos);
            firefly.localScale = Vector3.one;
            foreach (var kv in sparkViews) kv.Value.gameObject.SetActive((s.SparkMask & (1 << kv.Key)) == 0);
            foreach (var kv in crackedViews) kv.Value.SetActive((s.BrokenMask & (1 << kv.Key)) == 0);
        }

        // ---------- Цикл ----------
        void SetMode(Mode m)
        {
            mode = m;
            modeTime = 0f;
        }

        void Update()
        {
            modeTime += Time.deltaTime;
            AnimateIdle();

            Dir dir;
            bool tapped;
            bool gotInput = ReadInput(out dir, out tapped);

            if (demo && gotInput)
            {
                // Любое касание прерывает демо
                demo = false;
                levelIndex = Mathf.Clamp(PlayerPrefs.GetInt("lumen_level", 0), 0, levels.Count - 1);
                LoadLevel(levelIndex);
                SetMode(Mode.Title);
                return;
            }

            switch (mode)
            {
                case Mode.Title:
                    if (gotInput) SetMode(Mode.Playing);
                    else if (modeTime > AttractDelay) StartDemo();
                    break;
                case Mode.Playing:
                    if (demo) DemoStep();
                    else if (gotInput && !tapped) TryMove(dir);
                    break;
                case Mode.LevelDone:
                    if (modeTime > 1.6f) NextLevel();
                    break;
                case Mode.Finished:
                    if ((gotInput && modeTime > 1f) || (demo && modeTime > 3f))
                    {
                        demo = false;
                        LoadLevel(0);
                        SetMode(Mode.Title);
                    }
                    break;
            }

            if (toastTime > 0f) toastTime -= Time.deltaTime;
            FitCamera();
        }

        void AnimateIdle()
        {
            float t = Time.time;
            foreach (var kv in sparkViews)
            {
                float s = 1f + 0.12f * Mathf.Sin(t * 4f + kv.Key);
                kv.Value.localScale = new Vector3(s, s, 1f);
            }
            if (fireflyGlow != null)
            {
                float g = 2.2f + 0.25f * Mathf.Sin(t * 6f);
                fireflyGlow.transform.localScale = new Vector3(g, g, 1f);
            }
            if (exitRing != null)
            {
                bool open = Rules.ExitOpen(level, state);
                exitRing.color = open ? ExitOpen : ExitClosed;
                exitGlow.enabled = open;
                float r = open ? 0.8f + 0.08f * Mathf.Sin(t * 5f) : 0.8f;
                exitRing.transform.localScale = new Vector3(r, r, 1f);
                exitRing.transform.Rotate(0f, 0f, (open ? 90f : 20f) * Time.deltaTime);
            }
        }

        // ---------- Ходы ----------
        void TryMove(Dir d)
        {
            var r = Rules.Move(level, state, d);
            if (r.Outcome == MoveOutcome.Blocked)
            {
                StartCoroutine(Bump(d));
                return;
            }
            moves++;
            history.Push(state);
            StartCoroutine(Animate(r));
        }

        public void Undo()
        {
            if (mode != Mode.Playing || history.Count == 0) return;
            ApplyState(history.Pop());
            moves = Mathf.Max(0, moves - 1);
        }

        public void Restart()
        {
            if (mode != Mode.Playing) return;
            LoadLevel(levelIndex);
        }

        IEnumerator Bump(Dir d)
        {
            var origin = CellPos(state.Pos);
            var off = P.Of(d);
            var shift = new Vector3(off.X, -off.Y, 0f) * 0.12f;
            for (float t = 0f; t < 1f; t += Time.deltaTime * 8f)
            {
                firefly.localPosition = origin + shift * Mathf.Sin(t * Mathf.PI);
                yield return null;
            }
            firefly.localPosition = origin;
        }

        IEnumerator Animate(MoveResult r)
        {
            SetMode(Mode.Animating);
            var before = state;
            for (int i = 1; i < r.Path.Count; i++)
            {
                var a = CellPos(r.Path[i - 1]);
                var b = CellPos(r.Path[i]);
                for (float t = 0f; t < 1f; t += Time.deltaTime * SlideCellsPerSecond)
                {
                    firefly.localPosition = Vector3.Lerp(a, b, t);
                    yield return null;
                }
                firefly.localPosition = b;

                // Лёд ломается за спиной
                if (r.BreakSteps.Contains(i - 1))
                {
                    int ci = level.CrackedIndex(r.Path[i - 1]);
                    GameObject tile;
                    if (crackedViews.TryGetValue(ci, out tile)) StartCoroutine(Shrink(tile.transform, true));
                }
                if (r.SparkSteps.Contains(i))
                {
                    int si = level.SparkIndex(r.Path[i]);
                    Transform spark;
                    if (sparkViews.TryGetValue(si, out spark)) StartCoroutine(Pop(spark));
                    // Обновляем состояние, чтобы выход открылся прямо во время скольжения
                    state = new GameState(r.Path[i], state.SparkMask | (1 << si), state.BrokenMask);
                }
            }

            if (r.Outcome == MoveOutcome.Fell)
            {
                yield return Shrink(firefly, false);
                ShowToast("Пропасть! Шаг назад");
                yield return new WaitForSeconds(0.25f);
                ApplyState(before);
                history.Pop();
                SetMode(Mode.Playing);
                yield break;
            }

            state = r.State;
            if (r.Outcome == MoveOutcome.Won)
            {
                yield return Pop(firefly);
                CompleteLevel();
                yield break;
            }
            SetMode(Mode.Playing);
        }

        IEnumerator Pop(Transform t)
        {
            var start = t.localScale;
            for (float k = 0f; k < 1f; k += Time.deltaTime * 6f)
            {
                float s = 1f + 0.6f * k;
                t.localScale = start * s;
                yield return null;
            }
            if (t != firefly) t.gameObject.SetActive(false);
            t.localScale = start;
        }

        IEnumerator Shrink(Transform t, bool hide)
        {
            var start = t.localScale;
            for (float k = 0f; k < 1f; k += Time.deltaTime * 5f)
            {
                t.localScale = start * (1f - k);
                yield return null;
            }
            if (hide) t.gameObject.SetActive(false);
            t.localScale = start;
        }

        void CompleteLevel()
        {
            lastStars = moves <= par ? 3 : (moves <= par + 2 ? 2 : 1);
            if (!demo)
            {
                string key = "lumen_stars_" + levelIndex;
                PlayerPrefs.SetInt(key, Mathf.Max(PlayerPrefs.GetInt(key, 0), lastStars));
                PlayerPrefs.SetInt("lumen_level", Mathf.Min(levelIndex + 1, levels.Count - 1));
                PlayerPrefs.Save();
            }
            SetMode(Mode.LevelDone);
        }

        void NextLevel()
        {
            if (levelIndex + 1 >= levels.Count)
            {
                SetMode(Mode.Finished);
                return;
            }
            LoadLevel(levelIndex + 1);
            SetMode(Mode.Playing);
        }

        void ShowToast(string text)
        {
            toast = text;
            toastTime = 1.4f;
        }

        // ---------- Демо-режим ----------
        void StartDemo()
        {
            demo = true;
            demoTimer = 0f;
            LoadLevel(0);
            SetMode(Mode.Playing);
        }

        void DemoStep()
        {
            demoTimer += Time.deltaTime;
            if (demoTimer < DemoMoveDelay) return;
            demoTimer = 0f;

            // На уровнях с пропастями бот один раз ошибается, чтобы показать «шаг назад»
            if (!demoMistakeDone && level.Name.StartsWith("7.") && moves == 0)
            {
                demoMistakeDone = true;
                foreach (var d in Rules.AllDirs)
                {
                    if (Rules.Move(level, state, d).Outcome == MoveOutcome.Fell)
                    {
                        TryMove(d);
                        return;
                    }
                }
            }

            var sol = Solver.Solve(level, state);
            if (sol == null || sol.Count == 0)
            {
                LoadLevel(levelIndex);
                return;
            }
            TryMove(sol[0]);
        }

        // ---------- Ввод ----------
        bool ReadInput(out Dir dir, out bool tapped)
        {
            dir = Dir.Up;
            tapped = false;
            Vector2 releasePos;
            bool released = false;
            bool keyPressed = false;

#if ENABLE_INPUT_SYSTEM
            var pointer = Pointer.current;
            if (pointer != null)
            {
                if (pointer.press.wasPressedThisFrame) { pressing = true; pressPos = pointer.position.ReadValue(); }
                if (pressing && pointer.press.wasReleasedThisFrame) { pressing = false; released = true; }
            }
            releasePos = pointer != null ? pointer.position.ReadValue() : Vector2.zero;
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.upArrowKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame) { dir = Dir.Up; keyPressed = true; }
                else if (kb.downArrowKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame) { dir = Dir.Down; keyPressed = true; }
                else if (kb.leftArrowKey.wasPressedThisFrame || kb.aKey.wasPressedThisFrame) { dir = Dir.Left; keyPressed = true; }
                else if (kb.rightArrowKey.wasPressedThisFrame || kb.dKey.wasPressedThisFrame) { dir = Dir.Right; keyPressed = true; }
                if (kb.rKey.wasPressedThisFrame) Restart();
                if (kb.zKey.wasPressedThisFrame || kb.backspaceKey.wasPressedThisFrame) Undo();
            }
#else
            if (Input.GetMouseButtonDown(0)) { pressing = true; pressPos = Input.mousePosition; }
            if (pressing && Input.GetMouseButtonUp(0)) { pressing = false; released = true; }
            releasePos = Input.mousePosition;
            if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W)) { dir = Dir.Up; keyPressed = true; }
            else if (Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S)) { dir = Dir.Down; keyPressed = true; }
            else if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A)) { dir = Dir.Left; keyPressed = true; }
            else if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D)) { dir = Dir.Right; keyPressed = true; }
            if (Input.GetKeyDown(KeyCode.R)) Restart();
            if (Input.GetKeyDown(KeyCode.Z) || Input.GetKeyDown(KeyCode.Backspace)) Undo();
#endif
            if (keyPressed) return true;
            if (!released) return false;

            Vector2 delta = releasePos - pressPos;
            float threshold = Screen.height * SwipeThresholdScreen;
            if (delta.magnitude < threshold)
            {
                tapped = true;
                return !PointerOverButtons(pressPos);
            }
            // Экранная Y растёт вверх
            if (Mathf.Abs(delta.x) > Mathf.Abs(delta.y)) dir = delta.x > 0 ? Dir.Right : Dir.Left;
            else dir = delta.y > 0 ? Dir.Up : Dir.Down;
            return true;
        }

        bool PointerOverButtons(Vector2 screenPos)
        {
            // Кнопки интерфейса в верхних углах: касание по ним не считается касанием поля
            float guiY = Screen.height - screenPos.y;
            float u = Screen.height / 100f;
            return guiY < 12f * u && (screenPos.x < 16f * u || screenPos.x > Screen.width - 16f * u);
        }

        // ---------- Интерфейс ----------
        GUIStyle Style(float sizeU, Color color, TextAnchor anchor, bool bold)
        {
            var st = new GUIStyle(GUI.skin.label);
            st.fontSize = Mathf.RoundToInt(Screen.height / 100f * sizeU);
            st.normal.textColor = color;
            st.alignment = anchor;
            st.wordWrap = true;
            st.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            return st;
        }

        void OnGUI()
        {
            float u = Screen.height / 100f;
            float w = Screen.width;
            var white = new Color(1f, 1f, 1f, 0.95f);
            var dim = new Color(1f, 1f, 1f, 0.6f);

            if (mode == Mode.Title)
            {
                GUI.Label(new Rect(0, 16 * u, w, 10 * u), "LUMEN SLIDE", Style(6.5f, white, TextAnchor.MiddleCenter, true));
                GUI.Label(new Rect(0, 25 * u, w, 5 * u), "Головоломка о светлячке на льду", Style(2.6f, dim, TextAnchor.MiddleCenter, false));
                float a = 0.45f + 0.45f * Mathf.Sin(Time.time * 4f);
                GUI.Label(new Rect(0, 84 * u, w, 5 * u), "Свайпни, чтобы начать", Style(3f, new Color(1f, 1f, 1f, a), TextAnchor.MiddleCenter, false));
                return;
            }

            // Верхняя панель
            GUI.Label(new Rect(0, 3 * u, w, 5 * u), level.Name, Style(3.2f, white, TextAnchor.MiddleCenter, true));
            GUI.Label(new Rect(0, 8 * u, w, 4 * u), "Ходы: " + moves + "   ·   Лучшее: " + par, Style(2.4f, dim, TextAnchor.MiddleCenter, false));

            if (!demo && (mode == Mode.Playing || mode == Mode.Animating))
            {
                var btn = new GUIStyle(GUI.skin.button);
                btn.fontSize = Mathf.RoundToInt(2.2f * u);
                if (GUI.Button(new Rect(2 * u, 3 * u, 13 * u, 6 * u), "Назад", btn)) Undo();
                if (GUI.Button(new Rect(w - 15 * u, 3 * u, 13 * u, 6 * u), "Заново", btn)) Restart();
            }
            if (demo)
            {
                GUI.Label(new Rect(w - 16 * u, 3 * u, 14 * u, 5 * u), "ДЕМО", Style(2.2f, new Color(1f, 1f, 1f, 0.45f), TextAnchor.MiddleRight, false));
            }

            // Подсказка уровня
            if (mode != Mode.Finished)
            {
                GUI.Label(new Rect(6 * u, 86 * u, w - 12 * u, 9 * u), level.Hint, Style(2.6f, new Color(0.75f, 0.9f, 1f, 0.85f), TextAnchor.MiddleCenter, false));
            }

            if (toastTime > 0f)
            {
                GUI.Label(new Rect(0, 78 * u, w, 5 * u), toast, Style(3f, new Color(1f, 0.6f, 0.5f, Mathf.Clamp01(toastTime)), TextAnchor.MiddleCenter, true));
            }

            if (mode == Mode.LevelDone)
            {
                DrawPanel(u, w);
                GUI.Label(new Rect(0, 38 * u, w, 7 * u), "Уровень пройден", Style(4.2f, white, TextAnchor.MiddleCenter, true));
                string stars = new string('★', lastStars) + new string('☆', 3 - lastStars);
                GUI.Label(new Rect(0, 46 * u, w, 9 * u), stars, Style(7f, SparkColor, TextAnchor.MiddleCenter, false));
                GUI.Label(new Rect(0, 56 * u, w, 5 * u), "Ходы: " + moves + " из лучших " + par, Style(2.6f, dim, TextAnchor.MiddleCenter, false));
            }

            if (mode == Mode.Finished)
            {
                DrawPanel(u, w);
                int total = 0;
                for (int i = 0; i < levels.Count; i++) total += PlayerPrefs.GetInt("lumen_stars_" + i, 0);
                GUI.Label(new Rect(0, 38 * u, w, 8 * u), "Лес снова светится", Style(4.4f, white, TextAnchor.MiddleCenter, true));
                GUI.Label(new Rect(0, 47 * u, w, 5 * u), "Все 12 уровней пройдены", Style(2.8f, dim, TextAnchor.MiddleCenter, false));
                if (!demo)
                    GUI.Label(new Rect(0, 53 * u, w, 5 * u), "Звёзды: " + total + " из " + levels.Count * 3, Style(3f, SparkColor, TextAnchor.MiddleCenter, false));
            }
        }

        static Texture2D panelTex;

        void DrawPanel(float u, float w)
        {
            if (panelTex == null)
            {
                panelTex = new Texture2D(1, 1);
                panelTex.SetPixel(0, 0, new Color(0.02f, 0.03f, 0.08f, 0.82f));
                panelTex.Apply();
            }
            GUI.DrawTexture(new Rect(0, 34 * u, w, 30 * u), panelTex);
        }
    }
}
