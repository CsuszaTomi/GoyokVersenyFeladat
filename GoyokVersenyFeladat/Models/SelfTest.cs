using GoyokVersenyFeladat.Interfaces;
using GoyokVersenyFeladat.Models;
using System;

namespace GoyokVersenyFeladat.Minescript
{
    /// <summary>
    /// Egyszerű robot csak teszteléshez (a valódi UI-robot helyett).
    /// Térképjelek: '#' átfúrhatatlan kőzet / fal, '%' átfúrható kőzet, '@' arany, '.' üres,
    /// '>^<v' a robot kiinduló mezője és iránya (ez a töltőállomás).
    /// </summary>
    internal class SimpleRobot : IRobotController
    {
        private static readonly int[] DR = { 0, -1, 0, 1 }; // kelet, észak, nyugat, dél
        private static readonly int[] DC = { 1, 0, -1, 0 };
        private readonly char[][] grid;
        private readonly char[][] initialGrid;
        private readonly bool[][] supported;
        private int r, c, d;
        private int startR, startC, startD;
        private int energy;

        // Konfiguráció (a felületről állítható). Az alapértékek mellett az I. fordulós programok viselkedése nem változik.
        public int Capacity { get; set; } = int.MaxValue;
        public int StepCost { get; set; } = 0;
        public int TurnCost { get; set; } = 0;   // negyedfordulatonként
        public int MineCost { get; set; } = 0;
        public int DrillCost { get; set; } = 0;
        public int SupportCost { get; set; } = 0;

        public SimpleRobot(MapData map)
        {
            grid = new char[map.Height][];
            initialGrid = new char[map.Height][];
            supported = new bool[map.Height][];
            for (int i = 0; i < map.Height; i++)
            {
                grid[i] = map.Rows[i].ToCharArray();
                supported[i] = new bool[grid[i].Length];
                for (int j = 0; j < grid[i].Length; j++)
                {
                    int dir = ">^<v".IndexOf(grid[i][j]);
                    if (dir >= 0) { r = i; c = j; d = dir; grid[i][j] = '.'; }
                }
                initialGrid[i] = (char[])grid[i].Clone();
            }
            startR = r; startC = c; startD = d;
            energy = Capacity;
        }

        private int Front()
        {
            int nr = r + DR[d], nc = c + DC[d];
            if (nr < 0 || nc < 0 || nr >= grid.Length || nc >= grid[0].Length) return 1;
            return grid[nr][nc] == '#' || grid[nr][nc] == '%' ? 1 : grid[nr][nc] == '@' ? 2 : 0;
        }

        /// <summary>
        /// Üres-e a mező a beomlás szempontjából: a pályán belüli, nem kőzet és nem támasztékos mező.
        /// A pálya szélén kívüli mező nem üres.
        /// </summary>
        private bool IsEmpty(int row, int col)
        {
            if (row < 0 || col < 0 || row >= grid.Length || col >= grid[row].Length) return false;
            if (supported[row][col]) return false;
            return grid[row][col] != '#' && grid[row][col] != '%';
        }

        private int EmptyNeighbours(int row, int col)
        {
            int count = 0;
            for (int dr = -1; dr <= 1; dr++)
            {
                for (int dc = -1; dc <= 1; dc++)
                {
                    if ((dr != 0 || dc != 0) && IsEmpty(row + dr, col + dc)) count++;
                }
            }
            return count;
        }

        private void Spend(int cost)
        {
            if (energy < cost) throw new MineScriptException("E_NO_ENERGY");
            energy -= cost;
        }

        public void StepForward()
        {
            if (Front() == 1) throw new MineScriptException("E_BEDROCK_HIT");
            Spend(StepCost);
            r += DR[d]; c += DC[d];
        }

        public void TurnBy(int n)
        {
            Spend(TurnCost * n);
            d = (d + n) % 4;
        }

        public void MineHere()
        {
            if (grid[r][c] != '@') throw new MineScriptException("E_NO_GOLD");
            Spend(MineCost);
            grid[r][c] = '.';
        }

        public bool IsThere(string what) { return Front() == int.Parse(what); }

        public void Reset()
        {
            for (int i = 0; i < grid.Length; i++)
            {
                grid[i] = (char[])initialGrid[i].Clone();
                supported[i] = new bool[grid[i].Length];
            }
            r = startR; c = startC; d = startD;
            energy = Capacity;
        }

        public void DrillHere()
        {
            int nr = r + DR[d], nc = c + DC[d];
            bool inside = nr >= 0 && nc >= 0 && nr < grid.Length && nc < grid[nr].Length;
            if (!inside || grid[nr][nc] == '#') throw new MineScriptException("E_NOT_DRILLABLE");
            if (grid[nr][nc] != '%') throw new MineScriptException("E_NOTHING_TO_DRILL");
            Spend(DrillCost);
            grid[nr][nc] = '.';
            r = nr; c = nc; // a robot egy lépésben a kifúrt mezőre lép
            if (EmptyNeighbours(r, c) >= 6) throw new MineScriptException("E_COLLAPSE");
        }

        public void PlaceSupport()
        {
            Spend(SupportCost);
            supported[r][c] = true;
        }

        public void Recharge()
        {
            if (r != startR || c != startC) throw new MineScriptException("E_NOT_AT_STATION");
            energy = Capacity;
        }

        /// <summary>
        /// Az előtte lévő fal átfúrása biztonságos-e (nem kell hozzá energia, és semmit nem változtat).
        /// Ha az előtte lévő mező nem átfúrható kőzet, false.
        /// </summary>
        public bool IsDrillSafe()
        {
            int nr = r + DR[d], nc = c + DC[d];
            if (nr < 0 || nc < 0 || nr >= grid.Length || nc >= grid[nr].Length || grid[nr][nc] != '%') return false;
            return EmptyNeighbours(nr, nc) < 6;
        }

        public int GetEnergy() { return energy; }
    }

    internal static class SelfTest
    {
        /// <summary>
        /// Pl. a Main elején: SelfTest.Run("input_001.txt", "output_001.txt");
        /// </summary>
        public static void Run(string inputPath, string outputPath)
        {
            var (map, script) = new InputReader().ReadInput(inputPath);
            var program = new Tokenizer().Tokenize(script);
            var interpreter = new Interpreter(new VariableManager(), new SimpleRobot(map), new FileLogger(outputPath), Console.WriteLine);
            interpreter.Execute(program);
        }
    }
}