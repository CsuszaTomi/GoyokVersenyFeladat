using GoyokVersenyFeladat.Interfaces;
using GoyokVersenyFeladat.Minescript;
using GoyokVersenyFeladat.Models;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace GoyokVersenyFeladat
{
    public partial class MainWindow : Window
    {
        private static readonly SolidColorBrush ClrInput = new(Color.FromRgb(0x2A, 0x2D, 0x3A));
        private static readonly SolidColorBrush ClrInputBorder = new(Color.FromRgb(0x4A, 0x50, 0x70));
        private static readonly SolidColorBrush ClrInvalidBorder = new(Color.FromRgb(0xE0, 0x40, 0x40));
        private static readonly SolidColorBrush ClrLabel = new(Color.FromRgb(0xAA, 0xAA, 0xCC));
        private static readonly SolidColorBrush ClrHint = new(Color.FromRgb(0x44, 0x44, 0x44));
        private static readonly SolidColorBrush ClrDelete = new(Color.FromRgb(0x88, 0x88, 0x88));
        private static readonly SolidColorBrush ClrChildZone = new(Color.FromArgb(0x80, 0x18, 0x19, 0x22));
        private static readonly SolidColorBrush ClrElseZone = new(Color.FromArgb(0x80, 0x22, 0x14, 0x14));

        // A set blokk értékrészének fajtái (Params[1]) és a hozzájuk tartozó mezők:
        // Params: 0 = ident, 1 = fajta, 2 = első simpleval, 3 = operátor, 4 = második simpleval
        private const string KindSimple = "simple";   // set x to a
        private const string KindBinop = "a op b";    // set x to a op b
        private const string KindNot = "not";         // set x to not a
        private const string KindIsThere = "isThere"; // set x to isThere a
        private const string KindListAt = "xs at i";  // set x to xs at i
        private const string KindSize = "size xs";    // set x to size xs
        private const string KindIsSafe = "isSafe";   // set x to isSafe ahead
        private const string KindEnergy = "energy";   // set x to energy level
        private static readonly string[] SetKinds = [KindSimple, KindBinop, KindNot, KindIsThere, KindListAt, KindSize, KindIsSafe, KindEnergy];
        private static readonly string[] BinOperators = ["+", "-", "*", "=", "<>", "<", "<=", ">", ">=", "and", "or"];

        private readonly List<Block> _roots = new();

        public MainWindow()
        {
            InitializeComponent();
        }

        private void Block_MouseMove(object sender, MouseEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed) return;
            var border = (Border)sender;
            DragDrop.DoDragDrop(border, (string)border.Tag, DragDropEffects.Copy);
        }

        private void BlockPanel_Drop(object sender, DragEventArgs e)
        {
            string kw = e.Data.GetData(typeof(string)) as string;
            if (!IsAcceptedKeyword(kw)) return;
            _roots.Add(CreateBlock(kw, 0));
            Render();
        }

        /// <summary>
        /// Az isThere nem önálló blokk (értékblokk, csak a set része), ezért önmagában nem szúrható be.
        /// </summary>
        static bool IsAcceptedKeyword(string kw) => !string.IsNullOrEmpty(kw) && kw != "isThere";

        /// <summary>Az értékblokkok a paletta szerint önálló blokkok, de a set blokk egy-egy fajtájaként jönnek létre.</summary>
        static Block CreateBlock(string kw, int depth) => kw switch
        {
            "is_safe" => new Block { Keyword = "set", Depth = depth, Params = ["x", KindIsSafe] },
            "get_energy" => new Block { Keyword = "set", Depth = depth, Params = ["x", KindEnergy] },
            "list_get" => new Block { Keyword = "set", Depth = depth, Params = ["x", KindListAt] },
            "list_size" => new Block { Keyword = "set", Depth = depth, Params = ["x", KindSize] },
            _ => new Block { Keyword = kw, Depth = depth }
        };

        static bool IsListKind(string kind) => kind is KindListAt or KindSize;

        static bool IsControl(string kw) => kw is "if" or "ifelse" or "while";

        /// <summary>
        /// A blokk mélysége a fában (gyökér = 0), -1 ha nincs a fában.
        /// A mélységet a fából számoljuk, így nem függ a Block.Depth mezőtől.
        /// </summary>
        static int FindDepth(List<Block> list, Block target, int depth)
        {
            foreach (var b in list)
            {
                if (ReferenceEquals(b, target)) return depth;
                int d = FindDepth(b.Children, target, depth + 1);
                if (d >= 0) return d;
                d = FindDepth(b.ElseChildren, target, depth + 1);
                if (d >= 0) return d;
            }
            return -1;
        }

        void Render()
        {
            BlockPanel.Children.Clear();
            foreach (var node in _roots)
                BlockPanel.Children.Add(BuildUI(node, _roots));
            RefreshCode();
        }

        Border BuildUI(Block node, List<Block> siblings)
        {
            Brush bg = IsControl(node.Keyword)
                ? (Brush)FindResource("BlockCtrl")
                : node.Keyword is "set"
                    ? (Brush)FindResource("BlockVal")
                    : (Brush)FindResource("BlockCmd");

            var header = new StackPanel { Orientation = Orientation.Horizontal };

            string label = node.Keyword == "ifelse" ? "if-else" : node.Keyword;
            header.Children.Add(new TextBlock
            {
                Text = "● " + label,
                FontFamily = new FontFamily("Inter"),
                FontSize = 11,
                FontWeight = FontWeights.Medium,
                Foreground = Brushes.White,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            });

            AddParamFields(header, node);

            var del = new Button
            {
                Content = "✕",
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = ClrDelete,
                FontSize = 13,
                Cursor = Cursors.Hand,
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            del.Click += (_, _) => { siblings.Remove(node); Render(); };
            header.Children.Add(del);

            var stack = new StackPanel();
            stack.Children.Add(header);

            if (IsControl(node.Keyword))
            {
                stack.Children.Add(BuildChildZone(node, node.Children, ClrChildZone));
            }

            if (node.Keyword is "ifelse")
            {
                stack.Children.Add(new TextBlock
                {
                    Text = "else",
                    Foreground = new SolidColorBrush(Color.FromRgb(0xCC, 0x88, 0x44)),
                    FontFamily = new FontFamily("Consolas"),
                    FontSize = 11,
                    FontWeight = FontWeights.Bold,
                    Margin = new Thickness(4, 6, 0, 2)
                });
                stack.Children.Add(BuildChildZone(node, node.ElseChildren, ClrElseZone));
            }

            var outer = new Border
            {
                Background = bg,
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 4),
                AllowDrop = true,
                Child = stack
            };

            outer.MouseMove += (_, e2) =>
            {
                if (e2.LeftButton != MouseButtonState.Pressed) return;
                var pos = e2.GetPosition(BlockPanel);
                if (pos.X < 0 || pos.Y < 0 ||
                    pos.X > BlockPanel.ActualWidth ||
                    pos.Y > BlockPanel.ActualHeight)
                {
                    siblings.Remove(node);
                    Render();
                }
            };

            return outer;
        }

        Border BuildChildZone(Block parent, List<Block> childList, SolidColorBrush zoneBg)
        {
            var hint = new TextBlock
            {
                Text = "Húzz blokkot ide…",
                Foreground = ClrHint,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 10,
                Margin = new Thickness(2, 0, 0, 0)
            };

            var childPanel = new StackPanel { AllowDrop = true, Background = Brushes.Transparent };

            foreach (var child in childList)
            {
                hint.Visibility = Visibility.Collapsed;
                childPanel.Children.Add(BuildUI(child, childList));
            }

            DragEventHandler onDrop = (_, e2) =>
            {
                e2.Handled = true; // különben a külső panel is megkapná, és gyökérblokkot hozna létre

                string kw = e2.Data.GetData(typeof(string)) as string;
                if (!IsAcceptedKeyword(kw)) return;

                // Csak a vezérlőblokkok egymásba ágyazása korlátozott (max. 3 szint);
                // parancsblokk a legbelső szinten is elhelyezhető.
                int newDepth = FindDepth(_roots, parent, 0) + 1;
                if (IsControl(kw) && newDepth >= 3)
                {
                    MessageBox.Show("Maximum 3 szint mélységig ágyazhatsz be.",
                        "Mélység korlát", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                childList.Add(CreateBlock(kw, newDepth));
                Render();
            };

            childPanel.Drop += onDrop;
            childPanel.Children.Add(hint);

            // A Drop a zóna keretén is figyel: a keret belső margója és a gyerekblokkok fölé ejtés
            // is ide érkezik (felfelé buborékol), nem a gyökér panelre.
            var zone = new Border
            {
                Background = zoneBg,
                CornerRadius = new CornerRadius(5),
                Margin = new Thickness(12, 8, 0, 0),
                Padding = new Thickness(8, 6, 8, 6),
                MinHeight = 28,
                AllowDrop = true,
                Child = childPanel
            };
            zone.Drop += onDrop;
            return zone;
        }

        void AddParamFields(StackPanel header, Block node)
        {
            switch (node.Keyword)
            {
                case "step_forward":
                case "turn_by":
                    {
                        var tb = MakeTextBox(node.Params.Count > 0 ? node.Params[0] : "1", 40);
                        tb.TextChanged += (_, _) => SyncParam(node, 0, tb.Text);
                        header.Children.Add(tb);
                        break;
                    }
                case "print":
                    {
                        var tb = MakeTextBox(node.Params.Count > 0 ? node.Params[0] : "x", 72);
                        tb.TextChanged += (_, _) => SyncParam(node, 0, tb.Text);
                        header.Children.Add(tb);
                        break;
                    }
                case "list_new":
                    AddBox(header, node, 0, "xs", 52);
                    break;
                case "list_append":
                    AddBox(header, node, 0, "0", 52);
                    header.Children.Add(MakeLabel("to"));
                    AddBox(header, node, 1, "xs", 52);
                    break;
                case "list_set":
                    AddBox(header, node, 0, "xs", 52);
                    header.Children.Add(MakeLabel("at"));
                    AddBox(header, node, 1, "0", 40);
                    header.Children.Add(MakeLabel("to"));
                    AddBox(header, node, 2, "0", 52);
                    break;
                case "set":
                    {
                        AddSetFields(header, node);
                        break;
                    }
                case "if":
                case "ifelse":
                case "while":
                    {
                        // a feltétel egyetlen simpleval (ident | number | boolean-lit)
                        var tb = MakeTextBox(node.Params.Count > 0 ? node.Params[0] : "x", 72);
                        tb.TextChanged += (_, _) => SyncParam(node, 0, tb.Text);
                        header.Children.Add(tb);
                        break;
                    }
            }
        }

        /// <summary>
        /// set ⟨ident⟩ to ⟨calculatedval⟩: az érték fajtáját legördülő választja ki
        /// (simpleval | a op b | not a | isThere a), a hozzá tartozó mezőkkel.
        /// </summary>
        void AddSetFields(StackPanel header, Block node)
        {
            string kind = GetSetKind(node);

            // változónév: csak érvényes azonosító kerülhet a kódba
            var tbVar = MakeTextBox(node.Params.Count > 0 ? node.Params[0] : "x", 64);
            tbVar.TextChanged += (_, _) =>
            {
                bool ok = IsValidVarName(tbVar.Text);
                tbVar.BorderBrush = ok ? ClrInputBorder : ClrInvalidBorder;
                tbVar.ToolTip = ok ? null : "Érvénytelen változónév (betűvel kezdődjön, csak betű/szám lehet, és nem lehet kulcsszó)";
                if (ok) SyncParam(node, 0, tbVar.Text);
            };
            tbVar.LostFocus += (_, _) =>
            {
                if (IsValidVarName(tbVar.Text)) return;
                string rejected = tbVar.Text;
                tbVar.Text = SafeParam(node, 0, "x"); // visszaáll az utolsó érvényes névre
                MessageBox.Show($"A(z) \"{rejected}\" nem használható változónévnek: kulcsszó vagy érvénytelen azonosító.",
                    "Érvénytelen változónév", MessageBoxButton.OK, MessageBoxImage.Warning);
            };
            header.Children.Add(tbVar);
            header.Children.Add(MakeLabel("to"));

            // az érték fajtája
            var cbKind = MakeCombo(SetKinds, kind, 84);
            cbKind.SelectionChanged += (_, _) =>
            {
                string v = (cbKind.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? KindSimple;
                string old = GetSetKind(node);
                if (v == old) return;
                if ((IsListKind(old) || IsListKind(v)) && node.Params.Count > 2)
                    node.Params.RemoveRange(2, node.Params.Count - 2); // lista- és skalár operandus nem cserélhető fel
                SyncParam(node, 1, v);
                Dispatcher.BeginInvoke(new Action(Render)); // a mezők a fajtától függnek
            };
            header.Children.Add(cbKind);

            // első operandus (az isSafe és az energy fajtáknál nincs)
            if (kind != KindIsSafe && kind != KindEnergy)
            {
                var tbA = MakeTextBox(SafeParam(node, 2, DefaultFirst(kind)), 52);
                tbA.TextChanged += (_, _) => SyncParam(node, 2, tbA.Text);
                header.Children.Add(tbA);
            }

            if (kind == KindListAt)
            {
                header.Children.Add(MakeLabel("at"));
                var tbI = MakeTextBox(SafeParam(node, 4, "0"), 40);
                tbI.TextChanged += (_, _) => SyncParam(node, 4, tbI.Text);
                header.Children.Add(tbI);
            }

            if (kind == KindBinop)
            {
                var cbOp = MakeCombo(BinOperators, SafeParam(node, 3, "+"), 56);
                cbOp.SelectionChanged += (_, _) =>
                    SyncParam(node, 3, (cbOp.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "+");
                header.Children.Add(cbOp);

                var tbB = MakeTextBox(SafeParam(node, 4, "0"), 52);
                tbB.TextChanged += (_, _) => SyncParam(node, 4, tbB.Text);
                header.Children.Add(tbB);
            }
        }

        void AddBox(StackPanel header, Block node, int idx, string fallback, double width)
        {
            var tb = MakeTextBox(SafeParam(node, idx, fallback), width);
            tb.TextChanged += (_, _) => SyncParam(node, idx, tb.Text);
            header.Children.Add(tb);
        }

        static string DefaultFirst(string kind) => kind switch
        {
            KindNot => "true",
            KindIsThere => "1",
            KindListAt or KindSize => "xs",
            _ => "0"
        };

        // A MineScript újabb szavai: blokkban nem lehetnek változónevek (a Tokenizer.ReservedWords az 1. tag fájlja, ahhoz nem nyúlunk).
        static readonly HashSet<string> NewKeywords = new(StringComparer.OrdinalIgnoreCase)
        {
            "drill", "support", "recharge", "append", "new", "list", "at", "size", "isSafe", "ahead", "energy", "level"
        };

        static bool IsValidVarName(string name) => Tokenizer.IsValidIdentifier(name) && !NewKeywords.Contains(name);

        /// <summary>
        /// MineScript szöveg -> blokkfa (a kódgenerálás fordítottja, a behúzás adja a beágyazást).
        /// false, ha valamelyik sor nem képezhető le blokkra, vagy a beágyazás meghaladja a 3 szintet.
        /// </summary>
        static bool TryParseBlocks(string[] script, out List<Block> roots)
        {
            roots = new List<Block>();
            var open = new List<(int Indent, List<Block> Body)>(); // a nyitott vezérlőblokkok törzsei
            foreach (string raw in script)
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                int indent = 0;
                foreach (char ch in raw)
                {
                    if (ch == ' ') indent++;
                    else if (ch == '\t') indent += 4;
                    else break;
                }
                string[] t = raw.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);

                while (open.Count > 0 && open[^1].Indent >= indent) open.RemoveAt(open.Count - 1);
                List<Block> target = open.Count == 0 ? roots : open[^1].Body;

                if (t[0] == "else")
                {
                    Block prev = target.Count > 0 ? target[^1] : null;
                    if (t.Length != 1 || prev == null || prev.Keyword != "if") return false;
                    prev.Keyword = "ifelse";
                    open.Add((indent, prev.ElseChildren));
                    continue;
                }

                Block node = ParseLine(t);
                if (node == null) return false;
                node.Depth = open.Count;
                if (IsControl(node.Keyword))
                {
                    if (open.Count >= 3) return false;
                    open.Add((indent, node.Children));
                }
                target.Add(node);
            }
            return true;
        }

        static Block NewBlock(string keyword, params string[] p) => new Block { Keyword = keyword, Params = p.ToList() };

        static Block ParseLine(string[] t)
        {
            switch (t[0])
            {
                case "step" when t.Length == 3 && t[1] == "forward": return NewBlock("step_forward", t[2]);
                case "turn" when t.Length == 3 && t[1] == "by": return NewBlock("turn_by", t[2]);
                case "mine" when t.Length == 2 && t[1] == "here": return NewBlock("mine_here");
                case "drill" when t.Length == 2 && t[1] == "here": return NewBlock("drill_ahead");
                case "support" when t.Length == 2 && t[1] == "here": return NewBlock("place_support");
                case "recharge" when t.Length == 2 && t[1] == "here": return NewBlock("charge_battery");
                case "print" when t.Length == 2: return NewBlock("print", t[1]);
                case "if" when t.Length == 2: return NewBlock("if", t[1]);
                case "while" when t.Length == 2: return NewBlock("while", t[1]);
                case "append" when t.Length == 4 && t[2] == "to": return NewBlock("list_append", t[1], t[3]);
                case "set": return ParseSet(t);
            }
            return null;
        }

        static Block ParseSet(string[] t)
        {
            if (t.Length == 6 && t[2] == "at" && t[4] == "to") return NewBlock("list_set", t[1], t[3], t[5]);
            if (t.Length < 4 || t[2] != "to") return null;
            string name = t[1];
            switch (t.Length)
            {
                case 4 when t[3] is not ("not" or "isThere" or "new"):
                    return NewBlock("set", name, KindSimple, t[3]);
                case 5 when t[3] == "new" && t[4] == "list":
                    return NewBlock("list_new", name);
                case 5 when t[3] == "not":
                    return NewBlock("set", name, KindNot, t[4]);
                case 5 when t[3] == "isThere":
                    return NewBlock("set", name, KindIsThere, t[4]);
                case 5 when t[3] == "size":
                    return NewBlock("set", name, KindSize, t[4]);
                case 5 when t[3] == "isSafe" && t[4] == "ahead":
                    return NewBlock("set", name, KindIsSafe);
                case 5 when t[3] == "energy" && t[4] == "level":
                    return NewBlock("set", name, KindEnergy);
                case 6 when t[4] == "at":
                    return NewBlock("set", name, KindListAt, t[3], "", t[5]);
                case 6 when Array.IndexOf(BinOperators, t[4]) >= 0:
                    return NewBlock("set", name, KindBinop, t[3], t[4], t[5]);
            }
            return null;
        }

        string GetSetKind(Block node)
        {
            string k = SafeParam(node, 1, KindSimple);
            return Array.IndexOf(SetKinds, k) >= 0 ? k : KindSimple;
        }

        void SyncParam(Block node, int idx, string val)
        {
            while (node.Params.Count <= idx) node.Params.Add("");
            node.Params[idx] = val;
            RefreshCode();
        }

        void RefreshCode()
        {
            var sb = new StringBuilder();
            foreach (var node in _roots)
                AppendCode(sb, node, 0);
            CodeTextBlock.Text = sb.ToString();
        }

        void AppendCode(StringBuilder sb, Block node, int indent)
        {
            string pad = new string(' ', indent * 4);

            if (node.Keyword == "ifelse")
            {
                sb.AppendLine($"{pad}if {SafeParam(node, 0, "x")}");
                foreach (var child in node.Children)
                    AppendCode(sb, child, indent + 1);
                sb.AppendLine($"{pad}else");
                foreach (var child in node.ElseChildren)
                    AppendCode(sb, child, indent + 1);
                return;
            }

            string line = node.Keyword switch
            {
                "step_forward" => $"step forward {SafeParam(node, 0, "1")}",
                "turn_by" => $"turn by {SafeParam(node, 0, "1")}",
                "mine_here" => "mine here",
                "drill_ahead" => "drill here",
                "place_support" => "support here",
                "charge_battery" => "recharge here",
                "list_new" => $"set {SafeParam(node, 0, "xs")} to new list",
                "list_append" => $"append {SafeParam(node, 0, "0")} to {SafeParam(node, 1, "xs")}",
                "list_set" => $"set {SafeParam(node, 0, "xs")} at {SafeParam(node, 1, "0")} to {SafeParam(node, 2, "0")}",
                "print" => $"print {SafeParam(node, 0, "x")}",
                "set" => SetLine(node),
                "if" => $"if {SafeParam(node, 0, "x")}",
                "while" => $"while {SafeParam(node, 0, "x")}",
                _ => node.Keyword
            };
            sb.AppendLine(pad + line);
            foreach (var child in node.Children)
                AppendCode(sb, child, indent + 1);
        }

        string SetLine(Block node)
        {
            string kind = GetSetKind(node);
            string name = SafeParam(node, 0, "x");
            string a = SafeParam(node, 2, DefaultFirst(kind));
            return kind switch
            {
                KindBinop => $"set {name} to {a} {SafeParam(node, 3, "+")} {SafeParam(node, 4, "0")}",
                KindNot => $"set {name} to not {a}",
                KindIsThere => $"set {name} to isThere {a}",
                KindListAt => $"set {name} to {a} at {SafeParam(node, 4, "0")}",
                KindSize => $"set {name} to size {a}",
                KindIsSafe => $"set {name} to isSafe ahead",
                KindEnergy => $"set {name} to energy level",
                _ => $"set {name} to {a}"
            };
        }

        string SafeParam(Block node, int idx, string fallback = "") =>
            idx < node.Params.Count && !string.IsNullOrEmpty(node.Params[idx])
                ? node.Params[idx]
                : fallback;

        TextBox MakeTextBox(string text, double width) => new()
        {
            Text = text,
            Width = width,
            Background = ClrInput,
            Foreground = Brushes.White,
            BorderBrush = ClrInputBorder,
            BorderThickness = new Thickness(1),
            FontFamily = new FontFamily("Consolas"),
            FontSize = 11,
            Padding = new Thickness(4, 2, 4, 2),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 4, 0)
        };

        TextBlock MakeLabel(string text) => new()
        {
            Text = text,
            Foreground = ClrLabel,
            FontFamily = new FontFamily("Consolas"),
            FontSize = 11,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 4, 0)
        };

        ComboBox MakeCombo(string[] items, string selected, double width = 72)
        {
            var cb = new ComboBox
            {
                Width = width,
                Background = ClrInput,
                Foreground = Brushes.Black,
                BorderBrush = ClrInputBorder,
                BorderThickness = new Thickness(1),
                FontFamily = new FontFamily("Consolas"),
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 4, 0)
            };

            cb.Resources.Add(SystemColors.WindowBrushKey, ClrInput);
            cb.Resources.Add(SystemColors.WindowTextBrushKey, Brushes.Black);
            cb.Resources.Add(SystemColors.HighlightBrushKey, ClrInputBorder);
            cb.Resources.Add(SystemColors.HighlightTextBrushKey, Brushes.White);

            var itemStyle = new Style(typeof(ComboBoxItem));
            itemStyle.Setters.Add(new Setter(ComboBoxItem.ForegroundProperty, Brushes.Black));
            itemStyle.Setters.Add(new Setter(ComboBoxItem.BackgroundProperty, ClrInput));
            cb.ItemContainerStyle = itemStyle;

            foreach (var item in items)
                cb.Items.Add(new ComboBoxItem { Content = item, IsSelected = item == selected });

            return cb;
        }
    }
}