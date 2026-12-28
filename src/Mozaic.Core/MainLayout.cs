namespace Mozaic.Core;

/// <summary>
/// The main layout: one big window and the others in columns next to it ("layout main"). It is made of ordinary split
/// containers, so moving the focus, resizing and dragging work as everywhere else; <see cref="ArrangeMainLayouts"/>
/// brings the workspace back into this shape after windows came, left or were moved.
/// </summary>
public sealed partial class Tree
{
    public void ArrangeMainLayouts()
    {
        foreach (var ws in Workspaces.ToList())
            if (ws.MainLayout) ArrangeMain(ws);
    }

    public void SetMainLayout(Node ws, bool on)
    {
        if (ws.Kind != NodeKind.Workspace) return;
        ws.MainLayout = on;
        ForgetMain(ws);
        if (on) ArrangeMain(ws);
    }

    /// <summary>Sizes and places as if the main layout was just switched on, with the same main window.</summary>
    public void ResetMainLayout(Node ws)
    {
        if (!ws.MainLayout) return;
        ws.MainPercent = null;
        foreach (var w in TilingWindows(ws)) w.Percent = 0;
        foreach (var c in ws.Children) c.Percent = 0;
        ArrangeMain(ws, rebuild: true);
    }

    private static void ForgetMain(Node ws)
    {
        ws.MainWindow = null;
        ws.MainPercent = null;
        ws.MainSides.Clear();
    }

    /// <summary>Makes a window the main one; the main window itself changes places with the one used before it.</summary>
    public bool SwapWithMain(Node win)
    {
        var ws = WorkspaceOf(win);
        if (ws is not { MainLayout: true } || win.Kind != NodeKind.Window || win.InFloating) return false;
        ArrangeMain(ws);
        if (ws.MainWindow is not { } main) return false;
        if (win != main) return Swap(win, main);
        var other = FocusOrder(ws).FirstOrDefault(w => w != main && !w.InFloating);
        return other != null && Swap(main, other);
    }

    /// <summary>The tiled windows in the order they are laid out.</summary>
    private static List<Node> TilingWindows(Node n)
    {
        var list = new List<Node>();
        void Add(Node c)
        {
            if (c.Kind == NodeKind.Window) list.Add(c);
            foreach (var k in c.Children) Add(k);
        }
        Add(n);
        return list;
    }

    /// <summary>All windows below a con, the most recently used first.</summary>
    internal static List<Node> FocusOrder(Node n)
    {
        var list = new List<Node>();
        void Add(Node c)
        {
            if (c.Kind == NodeKind.Window) list.Add(c);
            foreach (var k in c.FocusStack) Add(k);
        }
        Add(n);
        return list;
    }

    private void ArrangeMain(Node ws, bool rebuild = false)
    {
        var windows = TilingWindows(ws);
        var sides = ws.MainSides; // the windows next to the main one, as they were left last time; true = in the left column
        if (windows.Count == 0)
        {
            ForgetMain(ws);
            return;
        }
        var recent = FocusOrder(ws);
        var main = ws.MainWindow;
        bool first = main == null, stays = main != null && windows.Contains(main);
        var added = windows.Where(w => w != main && !sides.ContainsKey(w)).ToList();
        bool removed = !first && (!stays || sides.Keys.Any(w => !windows.Contains(w)));
        var was = main;
        if (!stays) main = recent.First(w => !w.InFloating);
        else if (Options.MainTakesNew && added.Count > 0) main = added[^1];
        added.Remove(main!);

        var left = new List<Node>();
        var right = new List<Node>();
        int middle = windows.IndexOf(main!);
        for (int i = 0; i < windows.Count; i++)
        {
            var w = windows[i];
            if (w == main || added.Contains(w)) continue;
            if (w == was) right.Insert(0, w); // it made room for a new window
            // Where a window was moved to counts, unless the main window it was moved next to is another one now.
            else if (was == main ? i < middle : sides.GetValueOrDefault(w)) left.Add(w);
            else right.Add(w);
        }
        switch (Options.MainPosition)
        {
            case "left":
                right.InsertRange(0, left);
                left.Clear();
                right.AddRange(added);
                break;
            case "right":
                left.AddRange(right);
                right.Clear();
                left.AddRange(added);
                break;
            default:
                foreach (var w in added) (left.Count < right.Count ? left : right).Add(w);
                while ((removed || rebuild) && Math.Abs(left.Count - right.Count) > 1)
                {
                    var (from, to) = left.Count > right.Count ? (left, right) : (right, left);
                    to.Add(from[^1]);
                    from.RemoveAt(from.Count - 1);
                }
                break;
        }

        var columns = new List<List<Node>>();
        if (left.Count > 0) columns.Add(left);
        columns.Add(new List<Node> { main! });
        if (right.Count > 0) columns.Add(right);
        if (rebuild || !HasColumns(ws, columns)) BuildColumns(ws, columns, main!, left, right, recent);
        else if (columns.Count > 1) ws.MainPercent = main!.Percent; // it may have been resized

        ws.MainWindow = main;
        sides.Clear();
        foreach (var w in left) sides[w] = true;
        foreach (var w in right) sides[w] = false;
    }

    private static bool HasColumns(Node ws, List<List<Node>> columns)
    {
        if (ws.Children.Count != columns.Count || (ws.Layout != LayoutKind.SplitH && columns.Count > 1) || !ws.IsSplit) return false;
        for (int i = 0; i < columns.Count; i++)
        {
            var c = ws.Children[i];
            if (columns[i].Count == 1 ? c != columns[i][0] : c.Kind != NodeKind.Container || !c.Children.SequenceEqual(columns[i])) return false;
        }
        return true;
    }

    private void BuildColumns(Node ws, List<List<Node>> columns, Node main, List<Node> left, List<Node> right, List<Node> recent)
    {
        bool focusHere = Focused != null && Focused != ws && WorkspaceOf(Focused) == ws;
        // A column keeps its layout (tabs, for example), and its windows their share of it.
        var built = new List<Node>();
        foreach (var column in columns)
        {
            if (column.Count == 1)
            {
                built.Add(column[0]);
                continue;
            }
            var before = ws.Children.FirstOrDefault(c => c.Kind == NodeKind.Container && c.Children.Any(k => column.Contains(k) && ws.MainSides.GetValueOrDefault(k) == (column == left)));
            var con = new Node(NodeKind.Container)
            {
                Layout = before is { Layout: not LayoutKind.SplitH } ? before.Layout : LayoutKind.SplitV,
                LastSplitLayout = LayoutKind.SplitV,
            };
            foreach (var w in column)
            {
                if (w.Parent != before) w.Percent = 0;
                con.Children.Add(w);
            }
            built.Add(con);
        }

        var floating = ws.FocusStack.Where(n => n.InFloating).ToList();
        foreach (var c in ws.Children) c.Parent = null;
        ws.Children.Clear();
        ws.FocusStack.Clear();
        ws.Layout = ws.LastSplitLayout = LayoutKind.SplitH;
        int Rank(Node n) => n.Kind == NodeKind.Window ? recent.IndexOf(n) : n.Children.Min(recent.IndexOf);
        double wide = columns.Count == 1 ? 1 : Math.Clamp(ws.MainPercent ?? Options.MainWidth, 0.1, 0.9);
        foreach (var c in built)
        {
            c.Parent = ws;
            c.InFloating = false;
            c.Percent = c == main ? wide : (1 - wide) / (columns.Count - 1);
            ws.Children.Add(c);
            if (c.Kind == NodeKind.Window) continue;
            foreach (var w in c.Children) w.Parent = c;
            FixPercent(c);
            c.FocusStack.AddRange(c.Children.OrderBy(recent.IndexOf));
        }
        ws.FocusStack.AddRange(built.Concat(floating).OrderBy(Rank));
        if (columns.Count > 1) ws.MainPercent = wide;
        if (focusHere && !IsAttached(Focused!)) Focused = DescendFocused(ws); // a container that is gone
    }

    /// <summary>In the main layout windows change places when they are moved. Null: nothing is in that direction.</summary>
    private bool? MoveInMainLayout(Node con, Node ws, Direction dir)
    {
        if (con.Kind != NodeKind.Window) return false;
        ArrangeMain(ws);
        if (con.Parent is { Kind: NodeKind.Container } column && column.Orientation == dir.ToOrientation())
        {
            int i = column.Children.IndexOf(con) + (dir.IsBackward() ? -1 : 1);
            if (i >= 0 && i < column.Children.Count) return Swap(con, column.Children[i]);
        }
        if (dir.ToOrientation() == Orientation.Vertical) return false;
        var part = con.Parent!.Kind == NodeKind.Workspace ? con : con.Parent;
        int at = ws.Children.IndexOf(part) + (dir.IsBackward() ? -1 : 1);
        if (at >= 0 && at < ws.Children.Count) return Swap(con, DescendTilingFocused(ws.Children[at]));
        // The main window goes to the side that is still empty, and the next one takes its place.
        if (con != ws.MainWindow || Options.MainPosition is "left" or "right" || ws.MainSides.Count < 2) return null;
        var next = FocusOrder(ws).First(w => ws.MainSides.ContainsKey(w));
        if (!Swap(con, next)) return false;
        ws.MainSides[con] = dir.IsBackward();
        // The order of the windows decides about the column.
        var parent = con.Parent!;
        parent.Children.Remove(con);
        parent.FocusStack.Remove(con);
        FixPercent(parent);
        con.Parent = ws;
        con.Percent = 0;
        ws.Children.Insert(dir.IsBackward() ? 0 : ws.Children.Count, con);
        ws.FocusStack.Insert(0, con);
        FixPercent(ws);
        ArrangeMain(ws);
        return true;
    }

    /// <summary>Swapping with the main window makes the other one the main window.</summary>
    private static void SwapMainRoles(Node a, Node b)
    {
        var wa = WorkspaceOf(a);
        var wb = WorkspaceOf(b);
        if (wa is { MainLayout: true }) Role(wa, a, b);
        if (wb is { MainLayout: true } && wb != wa) Role(wb, b, a);

        static void Role(Node ws, Node leaves, Node comes)
        {
            bool isMain = ws.MainWindow == leaves, otherIsMain = ws.MainWindow == comes;
            bool hasSide = ws.MainSides.Remove(leaves, out bool side), otherHasSide = ws.MainSides.Remove(comes, out bool otherSide);
            if (isMain) ws.MainWindow = comes;
            else if (hasSide) ws.MainSides[comes] = side;
            if (otherIsMain) ws.MainWindow = leaves;
            else if (otherHasSide) ws.MainSides[leaves] = otherSide;
        }
    }
}
