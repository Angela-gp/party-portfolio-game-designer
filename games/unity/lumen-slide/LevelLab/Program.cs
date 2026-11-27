// Лаборатория уровней Lumen Slide.
//   dotnet run                — проверить все уровни солвером
//   dotnet run -- gen <w> <h> <sparks> <snow> <cracked> <holes> <parMin> <parMax> [seed] [walls%] [maxDead%]
//                             — сгенерировать кандидатов для нового урока
//   dotnet run -- export <file.json> — выгрузить уровни, решения и метрики (для схем и графиков)
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using LumenSlide.Core;

static class Program
{
    static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "gen") return Generate(args);
        if (args.Length > 1 && args[0] == "export") return Export(args[1]);
        return Check();
    }

    static string Arrows(List<Dir> sol) => string.Join("", sol.Select(d => "↑↓←→"[(int)d]));

    static int Check()
    {
        var levels = Levels.All();
        int failed = 0;
        Console.WriteLine($"{"Уровень",-22} {"Поле",5} {"Ход",4} {"Реш.",5} {"Сост.",6} {"Тупик%",7} {"Пропасть%",10}  Решение");
        foreach (var lv in levels)
        {
            var r = Solver.Analyze(lv);
            string sol = r.Solvable ? Arrows(r.Solution) : "НЕТ РЕШЕНИЯ";
            double dead = r.ReachableStates > 0 ? 100.0 * r.DeadEndStates / r.ReachableStates : 0;
            double fall = r.TotalMoves > 0 ? 100.0 * r.FallMoves / r.TotalMoves : 0;
            Console.WriteLine($"{lv.Name,-22} {lv.W + "x" + lv.H,5} {(r.Solvable ? r.Par.ToString() : "-"),4} {r.Solutions,5} {r.ReachableStates,6} {dead,6:0}% {fall,9:0}%  {sol}");
            if (!r.Solvable) { failed++; continue; }
            var s = GameState.Initial(lv);
            MoveOutcome last = MoveOutcome.Moved;
            foreach (var d in r.Solution) { var m = Rules.Move(lv, s, d); s = m.State; last = m.Outcome; }
            if (last != MoveOutcome.Won) { Console.WriteLine("   ОШИБКА: решение не воспроизводится"); failed++; }
        }
        Console.WriteLine(failed == 0 ? "\nВсе уровни проходимы." : $"\nПроблемных уровней: {failed}");
        return failed == 0 ? 0 : 1;
    }

    // ---------- Выгрузка для документации ----------
    static int Export(string file)
    {
        var sb = new StringBuilder("[\n");
        var levels = Levels.All();
        for (int li = 0; li < levels.Count; li++)
        {
            var lv = levels[li];
            var r = Solver.Analyze(lv);
            var cells = new List<string>();
            var s = GameState.Initial(lv);
            cells.Add($"[{s.Pos.X},{s.Pos.Y}]");
            foreach (var d in r.Solution)
            {
                var m = Rules.Move(lv, s, d);
                for (int i = 1; i < m.Path.Count; i++) cells.Add($"[{m.Path[i].X},{m.Path[i].Y}]");
                cells.Add("null");
                s = m.State;
            }
            double dead = 100.0 * r.DeadEndStates / Math.Max(1, r.ReachableStates);
            double fall = 100.0 * r.FallMoves / Math.Max(1, r.TotalMoves);
            var rows = new List<string>();
            for (int y = 0; y < lv.H; y++)
            {
                var row = new StringBuilder();
                for (int x = 0; x < lv.W; x++)
                {
                    var p = new P(x, y);
                    char c;
                    switch (lv.BaseCell(x, y))
                    {
                        case Cell.Wall: c = '#'; break;
                        case Cell.Hole: c = '_'; break;
                        case Cell.Snow: c = 'o'; break;
                        case Cell.Cracked: c = 'x'; break;
                        case Cell.Exit: c = 'E'; break;
                        default: c = lv.SparkIndex(p) >= 0 ? '*' : (p.Equals(lv.Start) ? 'S' : '.'); break;
                    }
                    row.Append(c);
                }
                rows.Add("\"" + row + "\"");
            }
            sb.Append($"  {{\"name\": \"{lv.Name}\", \"par\": {r.Par}, \"solutions\": {r.Solutions}, \"states\": {r.ReachableStates}, " +
                      $"\"dead\": {dead.ToString("0", System.Globalization.CultureInfo.InvariantCulture)}, \"fall\": {fall.ToString("0", System.Globalization.CultureInfo.InvariantCulture)}, " +
                      $"\"solution\": \"{Arrows(r.Solution)}\", \"rows\": [{string.Join(", ", rows)}], \"path\": [{string.Join(", ", cells)}]}}");
            sb.Append(li < levels.Count - 1 ? ",\n" : "\n");
        }
        sb.Append("]\n");
        System.IO.File.WriteAllText(file, sb.ToString());
        Console.WriteLine("Выгружено уровней: " + levels.Count + " → " + file);
        return 0;
    }

    // ---------- Генератор кандидатов ----------
    static int Generate(string[] a)
    {
        int w = int.Parse(a[1]), h = int.Parse(a[2]);
        int nSpark = int.Parse(a[3]), nSnow = int.Parse(a[4]), nCrack = int.Parse(a[5]), nHole = int.Parse(a[6]);
        int parMin = int.Parse(a[7]), parMax = int.Parse(a[8]);
        int seed = a.Length > 9 ? int.Parse(a[9]) : 1;
        int wallPct = a.Length > 10 ? int.Parse(a[10]) : 22;
        double maxDead = a.Length > 11 ? double.Parse(a[11]) : 100;
        var rng = new Random(seed);
        var found = new List<(double score, string[] rows, LevelReport rep)>();

        for (int attempt = 0; attempt < 60000 && found.Count < 400; attempt++)
        {
            var g = new char[w, h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    g[x, y] = (x == 0 || y == 0 || x == w - 1 || y == h - 1) ? '#' : (rng.Next(100) < wallPct ? '#' : '.');
            var free = new List<(int, int)>();
            for (int y = 1; y < h - 1; y++) for (int x = 1; x < w - 1; x++) if (g[x, y] == '.') free.Add((x, y));
            int need = 2 + nSpark + nSnow + nCrack + nHole;
            if (free.Count < need + 4) continue;
            Shuffle(free, rng);
            int i = 0;
            void Put(char c, int n) { for (int k = 0; k < n; k++) { var (x, y) = free[i++]; g[x, y] = c; } }
            Put('S', 1); Put('E', 1); Put('*', nSpark); Put('o', nSnow); Put('x', nCrack); Put('_', nHole);
            var rows = new string[h];
            for (int y = 0; y < h; y++) { var sb = new StringBuilder(); for (int x = 0; x < w; x++) sb.Append(g[x, y]); rows[y] = sb.ToString(); }

            var lv = new Level("gen", "", rows);
            var sol = Solver.Solve(lv, GameState.Initial(lv));
            if (sol == null || sol.Count < parMin || sol.Count > parMax) continue;
            var rep = Solver.Analyze(lv);
            if (rep.Solutions > 2) continue;

            // Механика должна работать на решение: без неё уровень решается иначе или вовсе не решается
            if (nSnow > 0 && !Matters(rows, 'o', '.', rep.Par)) continue;
            if (nCrack > 0 && !Matters(rows, 'x', '.', rep.Par)) continue;
            if (nHole > 0 && rep.FallMoves == 0) continue;
            if (!UsesAllMechanicsOnPath(lv, rep.Solution, nSnow > 0, nCrack > 0)) continue;

            double dead = 100.0 * rep.DeadEndStates / Math.Max(1, rep.ReachableStates);
            if (dead > maxDead) continue;
            double score = rep.Par * 3 + (rep.Solutions == 1 ? 4 : 0) + Math.Min(dead, 40) * 0.1 - Math.Abs(wallPct - 22) * 0;
            found.Add((score, rows, rep));
        }

        foreach (var f in found.OrderByDescending(f => f.score).Take(4))
        {
            double dead = 100.0 * f.rep.DeadEndStates / Math.Max(1, f.rep.ReachableStates);
            Console.WriteLine($"par {f.rep.Par}, решений {f.rep.Solutions}, состояний {f.rep.ReachableStates}, тупиков {dead:0}%, падений {f.rep.FallMoves}  {Arrows(f.rep.Solution)}");
            foreach (var r in f.rows) Console.WriteLine("    \"" + r + "\",");
            Console.WriteLine();
        }
        Console.WriteLine($"кандидатов: {found.Count}");
        return 0;
    }

    static bool Matters(string[] rows, char mech, char replace, int par)
    {
        var alt = rows.Select(r => r.Replace(mech, replace)).ToArray();
        var lv = new Level("alt", "", alt);
        var sol = Solver.Solve(lv, GameState.Initial(lv));
        return sol == null || sol.Count < par;
    }

    static bool UsesAllMechanicsOnPath(Level lv, List<Dir> sol, bool snow, bool crack)
    {
        bool stoppedOnSnow = !snow, broke = !crack;
        var s = GameState.Initial(lv);
        foreach (var d in sol)
        {
            var m = Rules.Move(lv, s, d);
            if (m.BreakSteps.Count > 0) broke = true;
            if (lv.CellAt(m.State.Pos, 0) == Cell.Snow) stoppedOnSnow = true;
            s = m.State;
        }
        return stoppedOnSnow && broke;
    }

    static void Shuffle<T>(List<T> list, Random rng)
    {
        for (int i = list.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); (list[i], list[j]) = (list[j], list[i]); }
    }
}
