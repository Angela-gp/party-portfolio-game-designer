// Lumen Slide — игровая логика без зависимостей от Unity.
// Её можно компилировать и тестировать отдельно (см. папку LevelLab).
using System;
using System.Collections.Generic;

namespace LumenSlide.Core
{
    public enum Dir { Up, Down, Left, Right }

    public enum Cell { Wall, Floor, Hole, Snow, Cracked, Exit }

    public enum MoveOutcome { Blocked, Moved, Fell, Won }

    [Serializable]
    public struct P : IEquatable<P>
    {
        public int X;
        public int Y;
        public P(int x, int y) { X = x; Y = y; }
        public static P operator +(P a, P b) => new P(a.X + b.X, a.Y + b.Y);
        public bool Equals(P o) => X == o.X && Y == o.Y;
        public override bool Equals(object obj) => obj is P o && Equals(o);
        public override int GetHashCode() => X * 397 ^ Y;
        public override string ToString() => $"({X},{Y})";

        public static P Of(Dir d)
        {
            switch (d)
            {
                case Dir.Up: return new P(0, -1);
                case Dir.Down: return new P(0, 1);
                case Dir.Left: return new P(-1, 0);
                default: return new P(1, 0);
            }
        }
    }

    /// <summary>
    /// Уровень в текстовом виде. Обозначения:
    /// # стена, . лёд, S старт, E выход, * искра (на льду),
    /// o снег (останавливает), x одноразовый лёд (ломается, когда с него сходишь),
    /// пробел или _ пропасть.
    /// Y растёт вниз: первая строка — верх поля.
    /// </summary>
    public sealed class Level
    {
        public readonly string Name;
        public readonly string Hint;
        public readonly int W;
        public readonly int H;
        public readonly P Start;
        public readonly List<P> Sparks = new List<P>();
        public readonly List<P> Cracked = new List<P>();
        readonly Cell[,] cells;
        readonly int[,] sparkIndex;
        readonly int[,] crackedIndex;

        public int AllSparksMask => (1 << Sparks.Count) - 1;

        public Level(string name, string hint, string[] rows)
        {
            Name = name;
            Hint = hint;
            H = rows.Length;
            W = 0;
            foreach (var r in rows) W = Math.Max(W, r.Length);
            cells = new Cell[W, H];
            sparkIndex = new int[W, H];
            crackedIndex = new int[W, H];
            bool hasStart = false;
            for (int y = 0; y < H; y++)
            {
                for (int x = 0; x < W; x++)
                {
                    char c = x < rows[y].Length ? rows[y][x] : ' ';
                    sparkIndex[x, y] = -1;
                    crackedIndex[x, y] = -1;
                    switch (c)
                    {
                        case '#': cells[x, y] = Cell.Wall; break;
                        case '.': cells[x, y] = Cell.Floor; break;
                        case 'S': cells[x, y] = Cell.Floor; Start = new P(x, y); hasStart = true; break;
                        case 'E': cells[x, y] = Cell.Exit; break;
                        case '*': cells[x, y] = Cell.Floor; sparkIndex[x, y] = Sparks.Count; Sparks.Add(new P(x, y)); break;
                        case 'o': cells[x, y] = Cell.Snow; break;
                        case 'x': cells[x, y] = Cell.Cracked; crackedIndex[x, y] = Cracked.Count; Cracked.Add(new P(x, y)); break;
                        case ' ':
                        case '_': cells[x, y] = Cell.Hole; break;
                        default: throw new ArgumentException($"Уровень '{name}': неизвестный символ '{c}'");
                    }
                }
            }
            if (!hasStart) throw new ArgumentException($"Уровень '{name}': нет старта S");
            if (Sparks.Count + Cracked.Count > 24) throw new ArgumentException($"Уровень '{name}': слишком много искр и ломкого льда");
        }

        public bool Inside(P p) => p.X >= 0 && p.Y >= 0 && p.X < W && p.Y < H;

        /// <summary>Клетка с учётом сломанного льда. За пределами поля — стена.</summary>
        public Cell CellAt(P p, int brokenMask)
        {
            if (!Inside(p)) return Cell.Wall;
            var c = cells[p.X, p.Y];
            if (c == Cell.Cracked && (brokenMask & (1 << crackedIndex[p.X, p.Y])) != 0) return Cell.Hole;
            return c;
        }

        public Cell BaseCell(int x, int y) => cells[x, y];
        public int SparkIndex(P p) => Inside(p) ? sparkIndex[p.X, p.Y] : -1;
        public int CrackedIndex(P p) => Inside(p) ? crackedIndex[p.X, p.Y] : -1;
    }

    public struct GameState : IEquatable<GameState>
    {
        public P Pos;
        public int SparkMask;
        public int BrokenMask;

        public GameState(P pos, int sparks, int broken) { Pos = pos; SparkMask = sparks; BrokenMask = broken; }
        public static GameState Initial(Level lv) => new GameState(lv.Start, 0, 0);
        public long Key => ((long)Pos.X << 56) | ((long)Pos.Y << 48) | ((long)SparkMask << 24) | (long)BrokenMask;
        public bool Equals(GameState o) => Key == o.Key;
        public override bool Equals(object obj) => obj is GameState o && Equals(o);
        public override int GetHashCode() => Key.GetHashCode();
    }

    public sealed class MoveResult
    {
        public MoveOutcome Outcome;
        public GameState State;
        /// <summary>Все клетки, через которые прошёл светлячок, включая стартовую.</summary>
        public readonly List<P> Path = new List<P>();
        /// <summary>Индексы шагов пути, на которых собрана искра.</summary>
        public readonly List<int> SparkSteps = new List<int>();
        /// <summary>Индексы шагов, после которых сломался лёд (клетка Path[i]).</summary>
        public readonly List<int> BreakSteps = new List<int>();
    }

    public static class Rules
    {
        public static bool ExitOpen(Level lv, GameState s) => s.SparkMask == lv.AllSparksMask;

        public static MoveResult Move(Level lv, GameState s, Dir d)
        {
            var r = new MoveResult();
            var step = P.Of(d);
            int sparks = s.SparkMask;
            int broken = s.BrokenMask;
            P cur = s.Pos;
            r.Path.Add(cur);

            while (true)
            {
                P next = cur + step;
                Cell c = lv.CellAt(next, broken);
                if (c == Cell.Wall) break;

                // Сходим с текущей клетки: одноразовый лёд ломается
                int ci = lv.CrackedIndex(cur);
                if (ci >= 0 && (broken & (1 << ci)) == 0)
                {
                    broken |= 1 << ci;
                    r.BreakSteps.Add(r.Path.Count - 1);
                }

                cur = next;
                r.Path.Add(cur);

                if (c == Cell.Hole)
                {
                    r.Outcome = MoveOutcome.Fell;
                    r.State = new GameState(cur, sparks, broken);
                    return r;
                }

                int si = lv.SparkIndex(cur);
                if (si >= 0 && (sparks & (1 << si)) == 0)
                {
                    sparks |= 1 << si;
                    r.SparkSteps.Add(r.Path.Count - 1);
                }

                if (c == Cell.Exit && sparks == lv.AllSparksMask)
                {
                    r.Outcome = MoveOutcome.Won;
                    r.State = new GameState(cur, sparks, broken);
                    return r;
                }

                if (c == Cell.Snow) break;
            }

            r.Outcome = r.Path.Count > 1 ? MoveOutcome.Moved : MoveOutcome.Blocked;
            r.State = new GameState(cur, sparks, broken);
            return r;
        }

        public static readonly Dir[] AllDirs = { Dir.Up, Dir.Down, Dir.Left, Dir.Right };
    }
}
