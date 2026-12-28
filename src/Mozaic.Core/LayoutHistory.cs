using System.Globalization;
using System.Text;

namespace Mozaic.Core;

/// <summary>How the windows were arranged at one moment: their containers, sizes and workspaces.</summary>
public sealed class TreeSnapshot
{
    private sealed record Item(Node? Window, LayoutKind Layout, LayoutKind LastSplit, double Percent, Rect? FloatRect, bool Scratchpad, bool Sticky, List<Item> Kids);

    private sealed record Workspace(string Name, string Output, LayoutKind Layout, LayoutKind LastSplit, LayoutKind? Default, bool Main,
        Node? MainWindow, double? MainPercent, Dictionary<Node, bool> MainSides, List<Item> Tiling, List<Item> Floating, List<Node> Recent);

    private readonly List<Workspace> _workspaces = new();
    private readonly List<Node> _scratchpad; // hidden in it
    private readonly Node? _focused;

    /// <summary>Two snapshots with the same signature show the same arrangement (the focus does not count).</summary>
    public string Signature { get; }

    public TreeSnapshot(Tree tree)
    {
        _focused = tree.FocusedWindow;
        var text = new StringBuilder();
        foreach (var ws in tree.Workspaces)
        {
            if (Tree.IsEmptyWorkspace(ws)) continue;
            var copy = new Workspace(ws.Name, ws.Parent!.Name, ws.Layout, ws.LastSplitLayout, ws.WorkspaceLayout, ws.MainLayout, ws.MainWindow,
                ws.MainPercent, new Dictionary<Node, bool>(ws.MainSides), ws.Children.Select(Copy).ToList(), ws.Floating.Select(Copy).ToList(),
                Tree.FocusOrder(ws));
            _workspaces.Add(copy);
            text.Append('\n').Append(ws.Name).Append('@').Append(ws.Parent.Name).Append(ws.MainLayout ? " main " : " ").Append(ws.Layout);
            foreach (var i in copy.Tiling) Describe(i, text);
            foreach (var i in copy.Floating) Describe(i, text);
        }
        _scratchpad = tree.Scratchpad.ToList();
        text.Append("\nscratchpad ").AppendJoin(' ', _scratchpad.Select(w => w.Id).Order());
        Signature = text.ToString();
    }

    private static Item Copy(Node n) =>
        new(n.Kind == NodeKind.Window ? n : null, n.Layout, n.LastSplitLayout, n.Percent, n.FloatRect, n.IsScratchpad, n.Sticky, n.Children.Select(Copy).ToList());

    private static void Describe(Item i, StringBuilder text)
    {
        text.Append(" (").Append(i.Percent.ToString("0.000", CultureInfo.InvariantCulture));
        if (i.Window is { } w) text.Append(" w").Append(w.Id).Append(w.InFloating ? " " + i.FloatRect : "");
        else text.Append(' ').Append(i.Layout);
        foreach (var k in i.Kids) Describe(k, text);
        text.Append(')');
    }

    /// <summary>
    /// Arranges the windows as they were. Windows that are gone are left out; those that came later stay on their
    /// workspace, next to the others.
    /// </summary>
    public void Restore(Tree tree)
    {
        var known = new HashSet<Node>();
        void Collect(Item i)
        {
            if (i.Window != null) known.Add(i.Window);
            i.Kids.ForEach(Collect);
        }
        foreach (var ws in _workspaces)
        {
            ws.Tiling.ForEach(Collect);
            ws.Floating.ForEach(Collect);
        }
        known.UnionWith(_scratchpad);
        known.RemoveWhere(w => !tree.IsAttached(w) && !tree.Scratchpad.Contains(w));
        tree.Rearrange(known, _focused, () =>
        {
            foreach (var saved in _workspaces)
            {
                var tiling = saved.Tiling.Select(i => Build(i, known, tree.Options.FlattenContainers)).OfType<Node>().ToList();
                var floating = saved.Floating.Select(i => Build(i, known, false)).OfType<Node>().ToList();
                if (tiling.Count + floating.Count == 0) continue;
                var ws = tree.FindWorkspace(saved.Name) ?? tree.CreateWorkspace(saved.Name, tree.FindOutput(saved.Output) ?? tree.FocusedOutput ?? tree.Outputs[0]);
                (ws.Layout, ws.LastSplitLayout, ws.WorkspaceLayout) = (saved.Layout, saved.LastSplit, saved.Default);
                (ws.MainLayout, ws.MainWindow, ws.MainPercent) = (saved.Main, saved.MainWindow, saved.MainPercent);
                ws.MainSides.Clear();
                foreach (var (w, left) in saved.MainSides) ws.MainSides[w] = left;
                foreach (var n in tiling) Tree.RestoreAttach(n, ws, false);
                foreach (var n in floating) Tree.RestoreAttach(n, ws, true);
                Tree.FixPercent(ws);
                Order(ws, saved.Recent);
            }
            foreach (var w in _scratchpad.Where(known.Contains))
            {
                w.IsScratchpad = true;
                w.Sticky = false;
                tree.Scratchpad.Add(w);
            }
        });
    }

    private static Node? Build(Item i, HashSet<Node> known, bool flatten)
    {
        if (i.Window is { } w)
        {
            if (!known.Contains(w)) return null;
            w.Percent = i.Percent;
            w.FloatRect = i.FloatRect;
            (w.IsScratchpad, w.Sticky) = (i.Scratchpad, i.Sticky);
            return w;
        }
        var con = new Node(NodeKind.Container) { Layout = i.Layout, LastSplitLayout = i.LastSplit, Percent = i.Percent };
        foreach (var k in i.Kids)
            if (Build(k, known, flatten) is { } n) Tree.RestoreAttach(n, con, false);
        if (con.Children.Count == 0) return null;
        if (flatten && con.IsSplit && con.Children.Count == 1 && i.Kids.Count > 1)
        {
            // The others are gone, like after closing them.
            var only = con.Children[0];
            only.Percent = con.Percent;
            only.Parent = null;
            return only;
        }
        Tree.FixPercent(con);
        return con;
    }

    private static int Order(Node n, List<Node> recent)
    {
        if (n.Kind == NodeKind.Window) return recent.IndexOf(n) is var at and >= 0 ? at : int.MaxValue;
        var ranked = n.FocusStack.Select(c => (Node: c, Rank: Order(c, recent))).OrderBy(c => c.Rank).ToList();
        n.FocusStack.Clear();
        n.FocusStack.AddRange(ranked.Select(c => c.Node));
        return ranked.Count > 0 ? ranked[0].Rank : int.MaxValue;
    }
}

/// <summary>The arrangements to go back to ("undo") and forward again ("redo").</summary>
public sealed class LayoutHistory(Tree tree)
{
    private const int MaxSteps = 50;
    /// <summary>Resizing with a held key is one step.</summary>
    private const int JoinMs = 1500;

    private readonly List<TreeSnapshot> _undo = new(), _redo = new();
    private string _lastKind = "";
    private Node? _lastFocus;
    private long _lastAt;

    public int UndoSteps => _undo.Count;
    public int RedoSteps => _redo.Count;

    /// <summary>Something may have changed the arrangement: remembers <paramref name="before"/> if it did.</summary>
    /// <param name="kind">Changes of the kind "resize" that follow each other closely are taken back together.</param>
    /// <param name="now">Time in milliseconds.</param>
    public void Record(TreeSnapshot before, string kind, long now)
    {
        if (before.Signature == new TreeSnapshot(tree).Signature) return;
        _redo.Clear();
        bool joined = kind == "resize" && _lastKind == kind && _lastFocus == tree.Focused && now - _lastAt < JoinMs && _undo.Count > 0;
        (_lastKind, _lastFocus, _lastAt) = (kind, tree.Focused, now);
        if (joined) return;
        _undo.Add(before);
        if (_undo.Count > MaxSteps) _undo.RemoveAt(0);
    }

    public bool Undo() => Step(_undo, _redo);

    public bool Redo() => Step(_redo, _undo);

    private bool Step(List<TreeSnapshot> from, List<TreeSnapshot> to)
    {
        _lastKind = "";
        while (from.Count > 0)
        {
            var target = from[^1];
            from.RemoveAt(from.Count - 1);
            var here = new TreeSnapshot(tree);
            target.Restore(tree);
            tree.ArrangeMainLayouts();
            // Closing a window may have made the step meaningless: go on to the one before.
            if (new TreeSnapshot(tree).Signature == here.Signature) continue;
            to.Add(here);
            return true;
        }
        return false;
    }
}
