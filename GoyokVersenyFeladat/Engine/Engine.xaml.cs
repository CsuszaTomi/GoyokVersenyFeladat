using GoyokVersenyFeladat.Interfaces;
using GoyokVersenyFeladat.Minescript;
using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace GoyokVersenyFeladat.Engine
{
    public partial class Engine : UserControl, IRobotController
    {
        // Mezők: 0 üres, 1 átfúrhatatlan kőzet (#), 2 arany (@), 3 átfúrható kőzet (%).
        // Az isThere kódjai: 0 üres, 1 fal, 2 arany. Az átfúrható kőzet az isThere szerint fal (1).
        private const int Empty = 0, Wall = 1, Gold = 2, Soft = 3;

        // Irányok: 0 kelet, 1 észak, 2 nyugat, 3 dél (a balra fordulás +1).
        private static readonly int[] DRow = { 0, -1, 0, 1 };
        private static readonly int[] DCol = { 1, 0, -1, 0 };

        private static Brush B(string hex) => (Brush)new BrushConverter().ConvertFromString(hex);
        private static readonly Brush Fog = B("#0D0F14"), Floor = B("#2B3142"), HardRock = B("#5C6478"),
            SoftRock = B("#8A7355"), RobotBrush = B("#4A8AF4"), Back = B("#1B1E27"),
            Timber = B("#C58B3C"), Bolt = B("#80E6C84A"), Ruin = B("#99601010");
        private static readonly Pen GridPen = new Pen(B("#1B1F2A"), 1);

        private int[,] start = new int[0, 0], cells = new int[0, 0];
        private bool[,] seen = new bool[0, 0], supported = new bool[0, 0];
        private int rows, cols, startRow, startCol, startDir, row, col, dir, mined, energy;
        private bool collapsed;
        private string note = "";

        // ---------- beállítások (a felületről állíthatók, a következő Reset() érvényesíti őket) ----------
        // Az alapértékek mellett (korlátlan energia, 0 költség) az I. fordulós programok viselkedése nem változik.

        public int Capacity { get; set; } = int.MaxValue;
        public int StepCost { get; set; } = 0;
        public int TurnCost { get; set; } = 0;   // negyedfordulatonként
        public int MineCost { get; set; } = 0;
        public int DrillCost { get; set; } = 0;
        public int SupportCost { get; set; } = 0;

        public bool Unlimited => Capacity == int.MaxValue;

        /// <summary>Kézi vezérlésnél lefut: a MainWindow ezen állítsa le a futó programot és ne naplózzon.</summary>
        public event Action ManualControl = delegate { };

        // A térkép külön elemre rajzol, amit a gyökér Grid első gyerekeként veszünk fel (a gombsor alatt marad).
        private sealed class Surface : FrameworkElement
        {
            public Action<DrawingContext, double, double> Paint = (dc, w, h) => { };

            protected override void OnRender(DrawingContext dc)
            {
                base.OnRender(dc);
                Paint(dc, ActualWidth, ActualHeight);
            }
        }

        private readonly Surface surface = new Surface();

        public Engine()
        {
            InitializeComponent();
            surface.Paint = Draw;
            surface.Margin = new Thickness(0, 0, 0, Bar.Height);
            ((Panel)Content).Children.Insert(0, surface);
        }

        /// <summary>A térkép sorai (csak a térkép, a "3 15" sor és a kód nélkül). Alaphelyzetbe is állít.</summary>
        public void LoadMap(string[] lines)
        {
            rows = lines.Length;
            cols = lines[0].Length;
            start = new int[rows, cols];
            for (int i = 0; i < rows; i++)
                for (int j = 0; j < cols; j++)
                {
                    char ch = j < lines[i].Length ? lines[i][j] : '.';
                    start[i, j] = ch == '#' ? Wall : ch == '@' ? Gold : ch == '%' ? Soft : Empty;
                    int d = ">^<v".IndexOf(ch);
                    if (d >= 0) { startRow = i; startCol = j; startDir = d; } // ez a töltőállomás is
                }
            Reset();
        }

        /// <summary>Térkép, robot, energia és támasztékok alaphelyzetbe (minden futtatás elején hívandó).</summary>
        public void Reset()
        {
            if (rows == 0) return;
            cells = (int[,])start.Clone();
            seen = new bool[rows, cols];
            supported = new bool[rows, cols];
            row = startRow; col = startCol; dir = startDir; mined = 0;
            energy = Capacity;
            collapsed = false;
            note = "";
            seen[row, col] = true;
            Redraw();
        }

        // ---------- IRobotController (hiba esetén a hibakód a kivétel szövege) ----------

        public void StepForward()
        {
            int k = Front();
            if (k == Wall || k == Soft) throw new MineScriptException("E_BEDROCK_HIT");
            Spend(StepCost);
            row += DRow[dir]; col += DCol[dir];
            seen[row, col] = true;
            Redraw();
        }

        /// <summary>
        /// fok = negyedfordulatok száma balra (nem fok!). Ha az energia csak egy részére elég,
        /// a robot addig fordul, amíg bírja, utána E_NO_ENERGY.
        /// </summary>
        public void TurnBy(int fok)
        {
            if (fok < 0) throw new MineScriptException("E_BAD_ARG");
            long possible = TurnCost == 0 ? fok : Math.Min(fok, energy / (long)TurnCost);
            dir = (int)((dir + possible) % 4);
            energy -= (int)(possible * TurnCost);
            Redraw();
            if (possible < fok) throw new MineScriptException("E_NO_ENERGY");
        }

        public void MineHere()
        {
            if (cells[row, col] != Gold) throw new MineScriptException("E_NO_GOLD");
            Spend(MineCost);
            cells[row, col] = Empty;
            mined++;
            Redraw();
        }

        /// <summary>objectType: "0" üres, "1" fal (az átfúrható kőzet is), "2" arany. A vizsgált mező felfedezetté válik.</summary>
        public bool IsThere(string objectType)
        {
            if (!int.TryParse(objectType, out int w) || w < 0 || w > 2) throw new MineScriptException("E_BAD_ARG");
            int fr = row + DRow[dir], fc = col + DCol[dir];
            if (InMap(fr, fc)) seen[fr, fc] = true;
            int k = Front();
            Redraw();
            return (k == Soft ? Wall : k) == w;
        }

        /// <summary>
        /// Fúrás: a robot előtti átfúrható kőzet kifúrása, és a robot egy lépésben a kifúrt mezőre lép.
        /// E_UNDRILLABLE (átfúrhatatlan kőzet vagy a pálya széle), E_NOTHING_TO_DRILL (nincs mit fúrni),
        /// E_NO_ENERGY, E_COLLAPSE (a kifúrt mező 8 szomszédja közül legalább 6 üres).
        /// </summary>
        public void DrillHere()
        {
            int fr = row + DRow[dir], fc = col + DCol[dir];
            int k = At(fr, fc);
            if (k == Wall) throw new MineScriptException("E_NOT_DRILLABLE");
            if (k != Soft) throw new MineScriptException("E_NOTHING_TO_DRILL");
            Spend(DrillCost);
            cells[fr, fc] = Empty;
            row = fr; col = fc;
            seen[row, col] = true;
            if (EmptyNeighbours(row, col) >= 6)
            {
                collapsed = true; // az egész bánya használhatatlan, a robot megsemmisül
                Redraw();
                throw new MineScriptException("E_COLLAPSE");
            }
            Redraw();
        }

        /// <summary>Támaszték a robot saját mezőjére (E_NO_ENERGY, ha nincs hozzá energia).</summary>
        public void PlaceSupport()
        {
            Spend(SupportCost);
            supported[row, col] = true;
            Redraw();
        }

        /// <summary>Töltés: csak a kiinduló mezőn (töltőállomás), teljesen feltölti az akkumulátort. Egyébként E_NOT_CHARGER.</summary>
        public void Recharge()
        {
            if (row != startRow || col != startCol) throw new MineScriptException("E_NOT_AT_STATION");
            energy = Capacity;
            Redraw();
        }

        /// <summary>
        /// Az előtte lévő fal átfúrása biztonságos-e (nem fogyaszt energiát, és semmit nem változtat).
        /// Ha az előtte lévő mező nem átfúrható kőzet, false.
        /// </summary>
        public bool IsDrillSafe()
        {
            int fr = row + DRow[dir], fc = col + DCol[dir];
            return At(fr, fc) == Soft && EmptyNeighbours(fr, fc) < 6;
        }

        public int GetEnergy() => energy;

        // ---------- kézi vezérlés (a gombok a XAML-ben) ----------

        private void Manual(Action a)
        {
            ManualControl();
            if (rows == 0 || collapsed) return;
            note = "";
            try { a(); }
            catch (MineScriptException ex)
            {
                // Falnak ütközés / nincs arany: hiba nélkül megáll. Az újabb hibákról a felhasználó értesül.
                if (ex.Code != "E_BEDROCK_HIT" && ex.Code != "E_NO_GOLD") note = ex.Code;
                Redraw();
            }
        }

        private void Turn_Click(object sender, RoutedEventArgs e) => Manual(() => TurnBy(1));
        private void Step_Click(object sender, RoutedEventArgs e) => Manual(StepForward);
        private void Mine_Click(object sender, RoutedEventArgs e) => Manual(MineHere);
        private void Drill_Click(object sender, RoutedEventArgs e) => Manual(DrillHere);
        private void Support_Click(object sender, RoutedEventArgs e) => Manual(PlaceSupport);
        private void Recharge_Click(object sender, RoutedEventArgs e) => Manual(Recharge);

        // ---------- belső segédek ----------

        private bool InMap(int r, int c) => r >= 0 && r < rows && c >= 0 && c < cols;

        /// <summary>A mező fajtája; a térképen kívüli mező átfúrhatatlan falnak számít.</summary>
        private int At(int r, int c) => InMap(r, c) ? cells[r, c] : Wall;

        private int Front() => At(row + DRow[dir], col + DCol[dir]);

        /// <summary>Üres-e a mező a beomlás szempontjából: pályán belüli kamra (arannyal együtt), támasztékot nem tartalmaz.</summary>
        private bool IsEmpty(int r, int c) => InMap(r, c) && !supported[r, c] && (cells[r, c] == Empty || cells[r, c] == Gold);

        private int EmptyNeighbours(int r, int c)
        {
            int count = 0;
            for (int dr = -1; dr <= 1; dr++)
                for (int dc = -1; dc <= 1; dc++)
                    if ((dr != 0 || dc != 0) && IsEmpty(r + dr, c + dc)) count++;
            return count;
        }

        private void Spend(int cost)
        {
            if (energy < cost) throw new MineScriptException("E_NO_ENERGY");
            energy -= cost;
        }

        // ---------- megjelenítés ----------

        private string SensorText()
        {
            if (collapsed) return "beomlott";
            int k = Front();
            if (k == Soft) return "átfúrható kőzet, fúrás " + (IsDrillSafe() ? "biztonságos" : "veszélyes");
            return k == Empty ? "üres" : k == Gold ? "arany" : "fal";
        }

        private void Redraw()
        {
            string en = Unlimited ? "korlátlan" : energy + "/" + Capacity;
            Status.Text = $"Arany: {mined}   Energia: {en}   Szenzor: {SensorText()}"
                          + (note == "" ? "" : "   Nem hajtható végre: " + note);
            surface.InvalidateVisual();
        }

        private void Draw(DrawingContext dc, double w, double h)
        {
            dc.DrawRectangle(Back, null, new Rect(0, 0, w, h));
            if (rows == 0) return;

            double top = Unlimited ? 0 : 20; // a korlátos energiát jelző sáv helye
            double s = Math.Min(w / cols, (h - top) / rows);
            if (s <= 0) return;
            double ox = (w - s * cols) / 2, oy = top + (h - top - s * rows) / 2;

            if (!Unlimited) DrawEnergyBar(dc, w);

            for (int i = 0; i < rows; i++)
                for (int j = 0; j < cols; j++)
                {
                    var rect = new Rect(ox + j * s, oy + i * s, s, s);
                    if (!seen[i, j]) { dc.DrawRectangle(Fog, GridPen, rect); continue; }

                    Brush b = cells[i, j] == Wall ? HardRock : cells[i, j] == Soft ? SoftRock : Floor;
                    dc.DrawRectangle(b, GridPen, rect);
                    if (cells[i, j] == Gold)
                        dc.DrawEllipse(Brushes.Gold, null, new Point(rect.X + s / 2, rect.Y + s / 2), s * 0.25, s * 0.25);
                    if (supported[i, j]) DrawSupport(dc, rect);
                }

            DrawCharger(dc, new Rect(ox + startCol * s, oy + startRow * s, s, s));
            DrawRobot(dc, ox, oy, s);

            if (collapsed) DrawRuin(dc, new Rect(ox, oy, s * cols, s * rows));
        }

        private void DrawEnergyBar(DrawingContext dc, double w)
        {
            double frac = Capacity <= 0 ? 0 : Math.Max(0, Math.Min(1, energy / (double)Capacity));
            double width = Math.Max(0, w - 16);
            dc.DrawRoundedRectangle(Floor, null, new Rect(8, 6, width, 8), 3, 3);
            Brush fill = frac > 0.5 ? Brushes.LimeGreen : frac > 0.2 ? Brushes.Gold : Brushes.OrangeRed;
            dc.DrawRoundedRectangle(fill, null, new Rect(8, 6, width * frac, 8), 3, 3);
        }

        /// <summary>Támaszték: két oszlop és egy gerenda a mezőn.</summary>
        private static void DrawSupport(DrawingContext dc, Rect r)
        {
            var pen = new Pen(Timber, Math.Max(2, r.Width * 0.09));
            double l = r.X + r.Width * 0.2, rt = r.X + r.Width * 0.8;
            double t = r.Y + r.Height * 0.15, bt = r.Bottom - r.Height * 0.15;
            dc.DrawLine(pen, new Point(l, t), new Point(l, bt));
            dc.DrawLine(pen, new Point(rt, t), new Point(rt, bt));
            dc.DrawLine(pen, new Point(l - r.Width * 0.05, t), new Point(rt + r.Width * 0.05, t));
        }

        /// <summary>Töltőállomás (a kiinduló mező): villám jel.</summary>
        private static void DrawCharger(DrawingContext dc, Rect r)
        {
            Point P(double x, double y) => new Point(r.X + x * r.Width, r.Y + y * r.Height);
            var geo = new StreamGeometry();
            using (var ctx = geo.Open())
            {
                ctx.BeginFigure(P(0.58, 0.12), true, true);
                foreach (var p in new[] { P(0.30, 0.55), P(0.48, 0.55), P(0.40, 0.90), P(0.70, 0.45), P(0.52, 0.45) })
                    ctx.LineTo(p, true, false);
            }
            geo.Freeze();
            dc.DrawGeometry(Bolt, null, geo);
        }

        private void DrawRobot(DrawingContext dc, double ox, double oy, double s)
        {
            double cx = ox + (col + 0.5) * s, cy = oy + (row + 0.5) * s;

            if (collapsed) // a robot megsemmisült
            {
                var x = new Pen(Brushes.OrangeRed, 3);
                dc.DrawLine(x, new Point(cx - s * 0.3, cy - s * 0.3), new Point(cx + s * 0.3, cy + s * 0.3));
                dc.DrawLine(x, new Point(cx - s * 0.3, cy + s * 0.3), new Point(cx + s * 0.3, cy - s * 0.3));
                return;
            }

            // háromszög a nézési irányba + szenzorcsík (zöld üres, piros fal, narancs átfúrható kőzet, arany)
            double dx = DCol[dir], dy = DRow[dir], px = -dy, py = dx;
            var tip = new Point(cx + dx * s * 0.35, cy + dy * s * 0.35);
            var left = new Point(cx - dx * s * 0.2 + px * s * 0.25, cy - dy * s * 0.2 + py * s * 0.25);
            var right = new Point(cx - dx * s * 0.2 - px * s * 0.25, cy - dy * s * 0.2 - py * s * 0.25);

            int f = Front();
            var beam = new Pen(f == Wall ? Brushes.Red : f == Soft ? Brushes.Orange : f == Gold ? Brushes.Gold : Brushes.LimeGreen, 3);
            dc.DrawLine(beam, tip, new Point(cx + dx * s * 0.95, cy + dy * s * 0.95));

            var geo = new StreamGeometry();
            using (var ctx = geo.Open())
            {
                ctx.BeginFigure(tip, true, true);
                ctx.LineTo(left, true, false);
                ctx.LineTo(right, true, false);
            }
            dc.DrawGeometry(RobotBrush, null, geo);
        }

        /// <summary>Beomlás: az egész bánya vörös árnyalatot kap és kiírja, hogy beomlott.</summary>
        private void DrawRuin(DrawingContext dc, Rect map)
        {
            dc.DrawRectangle(Ruin, null, map);
            double size = Math.Max(14, Math.Min(map.Width / 8, 48));
            var text = new FormattedText("BEOMLÁS", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
                size, Brushes.White, VisualTreeHelper.GetDpi(surface).PixelsPerDip);
            dc.DrawText(text, new Point(map.X + (map.Width - text.Width) / 2, map.Y + (map.Height - text.Height) / 2));
        }
    }
}