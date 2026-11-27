// Солвер уровней: поиск в ширину по всем состояниям (позиция + искры + сломанный лёд).
// Инструмент геймдизайнера: проверяет проходимость, считает минимум ходов (par)
// и находит тупики — состояния, из которых уровень уже не пройти.
using System.Collections.Generic;

namespace LumenSlide.Core
{
    public sealed class LevelReport
    {
        public bool Solvable;
        public List<Dir> Solution = new List<Dir>();
        public int Par => Solution.Count;
        public int ReachableStates;
        public int DeadEndStates;     // достижимые, но без пути к победе
        public int FallMoves;         // ходы, ведущие в пропасть
        public int TotalMoves;        // все не-пустые ходы из достижимых состояний
        public int Solutions;         // число различных кратчайших решений (до 1000)
    }

    public static class Solver
    {
        const int MaxStates = 200000;

        /// <summary>Кратчайшее решение из заданного состояния или null.</summary>
        public static List<Dir> Solve(Level lv, GameState from)
        {
            var start = from;
            var prev = new Dictionary<long, (long parent, Dir dir)>();
            var queue = new Queue<GameState>();
            prev[start.Key] = (-1, Dir.Up);
            queue.Enqueue(start);
            while (queue.Count > 0 && prev.Count < MaxStates)
            {
                var s = queue.Dequeue();
                foreach (var d in Rules.AllDirs)
                {
                    var r = Rules.Move(lv, s, d);
                    if (r.Outcome == MoveOutcome.Blocked || r.Outcome == MoveOutcome.Fell) continue;
                    if (r.Outcome == MoveOutcome.Won)
                    {
                        var path = new List<Dir> { d };
                        long k = s.Key;
                        while (prev[k].parent != -1)
                        {
                            path.Add(prev[k].dir);
                            k = prev[k].parent;
                        }
                        path.Reverse();
                        return path;
                    }
                    long key = r.State.Key;
                    if (prev.ContainsKey(key)) continue;
                    prev[key] = (s.Key, d);
                    queue.Enqueue(r.State);
                }
            }
            return null;
        }

        /// <summary>Полный анализ уровня для левел-дизайнера.</summary>
        public static LevelReport Analyze(Level lv)
        {
            var report = new LevelReport();
            var start = GameState.Initial(lv);
            var states = new Dictionary<long, GameState>();
            var dist = new Dictionary<long, int>();
            var ways = new Dictionary<long, int>();
            var edges = new Dictionary<long, List<long>>();
            var winners = new HashSet<long>();
            var queue = new Queue<GameState>();
            states[start.Key] = start;
            dist[start.Key] = 0;
            ways[start.Key] = 1;
            queue.Enqueue(start);
            int bestWin = int.MaxValue;
            int winWays = 0;

            while (queue.Count > 0 && states.Count < MaxStates)
            {
                var s = queue.Dequeue();
                int ds = dist[s.Key];
                var outs = new List<long>();
                edges[s.Key] = outs;
                foreach (var d in Rules.AllDirs)
                {
                    var r = Rules.Move(lv, s, d);
                    if (r.Outcome == MoveOutcome.Blocked) continue;
                    report.TotalMoves++;
                    if (r.Outcome == MoveOutcome.Fell) { report.FallMoves++; continue; }
                    if (r.Outcome == MoveOutcome.Won)
                    {
                        winners.Add(s.Key);
                        if (ds + 1 < bestWin) { bestWin = ds + 1; winWays = 0; }
                        if (ds + 1 == bestWin) winWays = System.Math.Min(1000, winWays + ways[s.Key]);
                        continue;
                    }
                    long key = r.State.Key;
                    outs.Add(key);
                    if (!states.ContainsKey(key))
                    {
                        states[key] = r.State;
                        dist[key] = ds + 1;
                        ways[key] = ways[s.Key];
                        queue.Enqueue(r.State);
                    }
                    else if (dist[key] == ds + 1)
                    {
                        ways[key] = System.Math.Min(1000, ways[key] + ways[s.Key]);
                    }
                }
            }

            report.ReachableStates = states.Count;

            // Обратный проход: какие состояния ещё могут привести к победе
            var canWin = new HashSet<long>(winners);
            bool changed = true;
            while (changed)
            {
                changed = false;
                foreach (var kv in edges)
                {
                    if (canWin.Contains(kv.Key)) continue;
                    foreach (var to in kv.Value)
                    {
                        if (canWin.Contains(to)) { canWin.Add(kv.Key); changed = true; break; }
                    }
                }
            }
            report.DeadEndStates = report.ReachableStates - canWin.Count;

            var sol = Solve(lv, start);
            report.Solvable = sol != null;
            if (sol != null) report.Solution = sol;
            report.Solutions = winWays;
            return report;
        }
    }
}
