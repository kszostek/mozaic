using Mozaic.Core;

namespace Mozaic.Tests;

public class MainLayoutTests
{
    private static Fixture MainAt(string position = "center", bool takesNew = false, bool twoOutputs = false)
    {
        var f = new Fixture(twoOutputs, new TreeOptions { MainPosition = position, MainWidth = 0.5, MainTakesNew = takesNew });
        f.Tree.SetMainLayout(f.Ws, true);
        return f;
    }

    private static Node Open(Fixture f, string name)
    {
        var w = f.Open(name);
        f.Tree.ArrangeMainLayouts();
        return w;
    }

    private static string Show(Fixture f)
    {
        f.Tree.ArrangeMainLayouts();
        return Fixture.Describe(f.Ws);
    }

    [Fact]
    public void Windows_go_to_the_shorter_column()
    {
        var f = MainAt();
        Open(f, "A");
        Assert.Equal("H[A]", Show(f));
        Open(f, "B");
        Assert.Equal("H[A B]", Show(f));
        Open(f, "C");
        Assert.Equal("H[C A B]", Show(f));
        Open(f, "D");
        Assert.Equal("H[C A V[B D]]", Show(f));
        Open(f, "E");
        Assert.Equal("H[V[C E] A V[B D]]", Show(f));
        Assert.Equal(0.5, f["A"].Percent, 3);
        Assert.Equal(0.25, f["B"].Parent!.Percent, 3);
    }

    [Theory]
    [InlineData("left", "H[A V[B C]]")]
    [InlineData("right", "H[V[B C] A]")]
    public void One_column_when_the_main_window_is_at_a_side(string position, string expected)
    {
        var f = MainAt(position);
        foreach (var n in new[] { "A", "B", "C" }) Open(f, n);
        Assert.Equal(expected, Show(f));
    }

    [Fact]
    public void New_windows_can_take_the_main_place()
    {
        var f = MainAt("left", takesNew: true);
        foreach (var n in new[] { "A", "B", "C" }) Open(f, n);
        Assert.Equal("H[C V[B A]]", Show(f));
    }

    [Fact]
    public void Switching_it_on_makes_the_focused_window_the_main_one()
    {
        var f = new Fixture(options: new TreeOptions { MainWidth = 0.6 });
        foreach (var n in new[] { "A", "B", "C", "D" }) f.Open(n);
        f.Tree.Focus(f["B"]);
        f.Tree.SetMainLayout(f.Ws, true);
        Assert.Equal("H[C B V[A D]]", Show(f));
        Assert.Equal(f["B"], f.Tree.Focused);
        Assert.Equal(0.6, f["B"].Percent, 3);
    }

    [Fact]
    public void Closing_the_main_window_promotes_the_one_used_before()
    {
        var f = MainAt();
        foreach (var n in new[] { "A", "B", "C", "D", "E" }) Open(f, n);
        f.Tree.Focus(f["B"]);
        f.Tree.Focus(f["A"]);
        f.Tree.Remove(f["A"]);
        Assert.Equal("H[V[C E] B D]", Show(f));
        Assert.Equal(f["B"], f.Tree.Focused);
        Assert.Equal(0.5, f["B"].Percent, 3);
    }

    [Fact]
    public void Columns_are_balanced_after_closing_windows()
    {
        var f = MainAt();
        foreach (var n in new[] { "A", "B", "C", "D", "E" }) Open(f, n);
        f.Tree.Remove(f["C"]);
        f.Tree.ArrangeMainLayouts();
        f.Tree.Remove(f["E"]);
        Assert.Equal("H[D A B]", Show(f));
    }

    [Fact]
    public void Moving_changes_places()
    {
        var f = MainAt();
        foreach (var n in new[] { "A", "B", "C", "D" }) Open(f, n); // C | A | B D
        f.Tree.Focus(f["D"]);
        Assert.True(f.Tree.MoveDirection(Direction.Up));
        Assert.Equal("H[C A V[D B]]", Show(f));
        Assert.True(f.Tree.MoveDirection(Direction.Left));
        Assert.Equal("H[C D V[A B]]", Show(f));
        Assert.Equal(f["D"], f.Ws.MainWindow);
        Assert.True(f.Tree.MoveDirection(Direction.Left));
        Assert.Equal("H[D C V[A B]]", Show(f));
        Assert.Equal(f["D"], f.Tree.Focused);
        Assert.False(f.Tree.MoveDirection(Direction.Left)); // no monitor there
        Assert.False(f.Tree.MoveDirection(Direction.Down));
        Assert.Equal("H[D C V[A B]]", Show(f));
    }

    [Fact]
    public void The_main_window_can_move_to_the_empty_side()
    {
        var f = MainAt();
        foreach (var n in new[] { "A", "B" }) Open(f, n);
        f.Tree.SetMainLayout(f.Ws, false);
        f.Tree.SetMainLayout(f.Ws, true); // B | A
        f.Open("C", focus: false);
        f.Tree.ArrangeMainLayouts();
        f.Tree.Remove(f["C"]);
        Assert.Equal("H[B A]", Show(f));
        f.Tree.Focus(f["A"]);
        Assert.True(f.Tree.MoveDirection(Direction.Left));
        Assert.Equal("H[A B]", Show(f));
        Assert.Equal(f["A"], f.Ws.MainWindow);
    }

    [Fact]
    public void Moving_outwards_goes_to_the_next_monitor()
    {
        var f = MainAt(twoOutputs: true);
        foreach (var n in new[] { "A", "B" }) Open(f, n);
        f.Tree.Focus(f["B"]);
        Assert.True(f.Tree.MoveDirection(Direction.Right));
        Assert.Equal("2", Tree.WorkspaceOf(f["B"])!.Name);
        f.Tree.Focus(f["A"]);
        Assert.Equal("H[A]", Show(f));
    }

    [Fact]
    public void The_main_window_changes_with_a_swap()
    {
        var f = MainAt();
        foreach (var n in new[] { "A", "B", "C" }) Open(f, n); // C | A | B
        Assert.True(f.Tree.SwapWithMain(f["B"]));
        Assert.Equal("H[C B A]", Show(f));
        Assert.Equal(f["B"], f.Ws.MainWindow);
        f.Tree.Focus(f["C"]);
        f.Tree.Focus(f["B"]);
        Assert.True(f.Tree.SwapWithMain(f["B"])); // already the main one: changes places with the one used before
        Assert.Equal("H[B C A]", Show(f));
    }

    [Fact]
    public void The_width_stays_as_resized()
    {
        var f = MainAt();
        foreach (var n in new[] { "A", "B" }) Open(f, n);
        f.Tree.ResizeTiling(f["A"], width: true, ppt: 0.2, px: null);
        f.Tree.ArrangeMainLayouts();
        double wide = f["A"].Percent;
        Assert.True(wide > 0.6);
        Open(f, "C");
        Open(f, "D");
        Assert.Equal(wide, f["A"].Percent, 3);
        f.Tree.ResetMainLayout(f.Ws);
        Assert.Equal(0.5, f["A"].Percent, 3);
    }

    [Fact]
    public void A_column_can_have_tabs()
    {
        var f = MainAt("left");
        foreach (var n in new[] { "A", "B", "C" }) Open(f, n);
        f.Tree.SetLayout(LayoutKind.Tabbed, f["C"]);
        Assert.True(f.Ws.MainLayout);
        Open(f, "D");
        Assert.Equal("H[A T[B C D]]", Show(f));
        f.Tree.Remove(f["B"]);
        Assert.Equal("H[A T[C D]]", Show(f));
    }

    [Fact]
    public void Another_layout_for_the_workspace_ends_it()
    {
        var f = MainAt();
        foreach (var n in new[] { "A", "B" }) Open(f, n);
        f.Tree.SetLayout(LayoutKind.SplitV, f["A"]);
        Assert.False(f.Ws.MainLayout);
        Open(f, "C");
        Assert.Equal("V[A B C]", Show(f));
    }

    [Fact]
    public void Dropping_a_window_next_to_the_main_one_changes_its_column()
    {
        var f = MainAt();
        foreach (var n in new[] { "A", "B", "C", "D" }) Open(f, n); // C | A | B D
        f.Tree.MoveNextTo(f["D"], f["A"], Direction.Left);
        Assert.Equal("H[V[C D] A B]", Show(f));
        f.Tree.MoveNextTo(f["C"], f["B"], Direction.Down);
        Assert.Equal("H[D A V[B C]]", Show(f));
    }

    [Fact]
    public void New_workspaces_can_start_with_it()
    {
        var f = new Fixture(options: new TreeOptions { MainByDefault = true });
        foreach (var n in new[] { "A", "B", "C" }) Open(f, n);
        Assert.Equal("H[C A B]", Show(f));
    }
}

public class LayoutHistoryTests
{
    private readonly Fixture _f = new();
    private readonly LayoutHistory _history;
    private long _now;

    public LayoutHistoryTests() => _history = new LayoutHistory(_f.Tree);

    private void Do(Action change, string kind = "move", int later = 5000)
    {
        var before = new TreeSnapshot(_f.Tree);
        change();
        _f.Tree.ArrangeMainLayouts();
        _history.Record(before, kind, _now += later);
    }

    private string Shown => Fixture.Describe(_f.Ws);

    [Fact]
    public void Goes_back_and_forward()
    {
        foreach (var n in new[] { "A", "B", "C" }) _f.Open(n);
        Do(() => _f.Tree.MoveDirection(Direction.Left));
        Do(() => _f.Tree.SetLayout(LayoutKind.Tabbed));
        var last = Shown;
        Assert.NotEqual("H[A B C]", last);
        Assert.True(_history.Undo());
        Assert.True(_history.Undo());
        Assert.Equal("H[A B C]", Shown);
        Assert.Equal(_f["C"], _f.Tree.Focused);
        Assert.False(_history.Undo());
        Assert.True(_history.Redo());
        Assert.True(_history.Redo());
        Assert.Equal(last, Shown);
        Assert.False(_history.Redo());
    }

    [Fact]
    public void Remembers_what_was_hidden_in_the_scratchpad()
    {
        foreach (var n in new[] { "A", "B", "C" }) _f.Open(n);
        var c = _f["C"];
        Do(() => _f.Tree.MoveToScratchpad(c));
        Assert.Equal("H[A B]", Shown);
        Do(() => _f.Tree.ScratchpadShow());
        Assert.True(c.InFloating);
        _history.Undo();
        Assert.Equal(new[] { c }, _f.Tree.Scratchpad);
        Assert.True(c.IsScratchpad);
        Assert.Null(c.Parent);
        _history.Undo();
        Assert.Empty(_f.Tree.Scratchpad);
        Assert.False(c.IsScratchpad);
        Assert.Equal("H[A B C]", Shown);
        _history.Redo();
        _history.Redo();
        Assert.True(c.InFloating && c.IsScratchpad);
        Assert.Empty(_f.Tree.Scratchpad);
    }

    [Fact]
    public void A_change_ends_what_can_be_done_again()
    {
        foreach (var n in new[] { "A", "B", "C" }) _f.Open(n);
        Do(() => _f.Tree.MoveDirection(Direction.Left));
        _history.Undo();
        Do(() => _f.Tree.SetLayout(LayoutKind.Tabbed));
        Assert.Equal(0, _history.RedoSteps);
        Assert.Equal(1, _history.UndoSteps);
    }

    [Fact]
    public void Nothing_is_remembered_when_nothing_changed()
    {
        _f.Open("A");
        Do(() => _f.Tree.MoveDirection(Direction.Left));
        Do(() => _f.Tree.Focus(_f["A"]));
        Assert.Equal(0, _history.UndoSteps);
    }

    [Fact]
    public void A_held_resize_key_is_one_step()
    {
        _f.Open("A");
        _f.Open("B");
        for (int i = 0; i < 5; i++) Do(() => _f.Tree.ResizeTiling(_f["B"], true, 0.05, null), "resize", later: 100);
        Assert.Equal(1, _history.UndoSteps);
        Do(() => _f.Tree.ResizeTiling(_f["B"], true, 0.05, null), "resize", later: 3000);
        Assert.Equal(2, _history.UndoSteps);
        _history.Undo();
        _history.Undo();
        Assert.Equal(0.5, _f["B"].Percent, 3);
    }

    [Fact]
    public void Brings_a_window_back_from_another_workspace()
    {
        foreach (var n in new[] { "A", "B", "C" }) _f.Open(n);
        var ws = _f.Ws;
        Do(() => _f.Tree.MoveToWorkspace(_f["B"], _f.Tree.GetOrCreateWorkspace("7")));
        Assert.Equal("H[A C]", Shown);
        _history.Undo();
        Assert.Equal("H[A B C]", Shown);
        Assert.Same(ws, _f.Ws);
        Assert.Null(_f.Tree.FindWorkspace("7"));
        _history.Redo();
        Assert.Equal("7", Tree.WorkspaceOf(_f["B"])!.Name);
    }

    [Fact]
    public void Windows_that_closed_or_opened_since_then_are_no_problem()
    {
        foreach (var n in new[] { "A", "B", "C" }) _f.Open(n);
        Do(() => _f.Tree.SetLayout(LayoutKind.Tabbed));
        _f.Tree.Remove(_f["B"]);
        _f.Open("D");
        Assert.True(_history.Undo());
        Assert.Equal("H[A C D]", Shown);
        Assert.Null(_f["B"].Parent);
    }

    [Fact]
    public void Floating_and_the_scratchpad_can_be_taken_back()
    {
        foreach (var n in new[] { "A", "B" }) _f.Open(n);
        Do(() => _f.Tree.SetFloating(_f["B"], true));
        Assert.Single(_f.Ws.Floating);
        Do(() => _f.Tree.MoveToScratchpad(_f["A"]));
        Assert.Single(_f.Tree.Scratchpad);
        _history.Undo();
        Assert.Empty(_f.Tree.Scratchpad);
        Assert.False(_f["A"].IsScratchpad);
        _history.Undo();
        Assert.Empty(_f.Ws.Floating);
        Assert.Equal("H[A B]", Shown);
    }

    [Fact]
    public void The_main_layout_can_be_taken_back()
    {
        foreach (var n in new[] { "A", "B", "C" }) _f.Open(n);
        Do(() => _f.Tree.SetMainLayout(_f.Ws, true));
        Do(() => _f.Tree.SwapWithMain(_f["A"]));
        Assert.Equal(_f["A"], _f.Ws.MainWindow);
        _history.Undo();
        Assert.Equal(_f["C"], _f.Ws.MainWindow);
        _history.Undo();
        Assert.False(_f.Ws.MainLayout);
        Assert.Equal("H[A B C]", Shown);
    }

    /// <summary>Many random changes: the tree stays sound, and everything can be taken back step by step.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Random_changes_can_be_taken_back(int seed)
    {
        var random = new Random(seed);
        var f = new Fixture(twoOutputs: true, new TreeOptions { MainPosition = new[] { "center", "left", "right" }[seed % 3], MainTakesNew = seed % 2 == 0 });
        var history = new LayoutHistory(f.Tree);
        var names = Enumerable.Range(0, 7).Select(i => "W" + i).ToList();
        foreach (var n in names) f.Open(n);
        var states = new List<string>();
        for (int step = 0; step < 400; step++)
        {
            var win = f[names[random.Next(names.Count)]];
            var other = f[names[random.Next(names.Count)]];
            var dir = (Direction)random.Next(4);
            if (win.Parent != null && random.Next(3) > 0) f.Tree.Focus(win);
            var before = new TreeSnapshot(f.Tree);
            int undoBefore = history.UndoSteps;
            switch (random.Next(13))
            {
                case 0 or 1: f.Tree.MoveDirection(dir); break;
                case 2: f.Tree.Split(random.Next(2) == 0 ? Orientation.Horizontal : Orientation.Vertical); break;
                case 3: f.Tree.SetLayout((LayoutKind)random.Next(4)); break;
                case 4: f.Tree.SetMainLayout(f.Ws, !f.Ws.MainLayout); break;
                case 5: f.Tree.Swap(win, other); break;
                case 6: if (win.Parent != null) f.Tree.MoveNextTo(win, other, dir); break;
                case 7: if (win.Parent != null) f.Tree.MoveToWorkspace(win, f.Tree.GetOrCreateWorkspace(random.Next(1, 5).ToString())); break;
                case 8: if (win.Parent != null) f.Tree.SetFloating(win, !win.InFloating); break;
                case 9: if (win.Parent != null && !win.InFloating) f.Tree.ResizeTiling(win, random.Next(2) == 0, 0.07, null); break;
                case 10: f.Tree.SwapWithMain(win); break;
                case 11: f.Tree.MoveToScratchpad(win); break;
                case 12: f.Tree.ScratchpadShow(); break;
            }
            f.Tree.ArrangeMainLayouts();
            Check(f, names);
            history.Record(before, "move", step * 10_000);
            if (history.UndoSteps > undoBefore || undoBefore == 50 && before.Signature != new TreeSnapshot(f.Tree).Signature) states.Add(before.Signature);
        }
        var last = new TreeSnapshot(f.Tree).Signature;
        int steps = 0;
        while (history.Undo())
        {
            steps++;
            Check(f, names);
            Assert.Equal(states[^steps], new TreeSnapshot(f.Tree).Signature);
        }
        Assert.Equal(50, steps);
        while (history.Redo()) steps--;
        Assert.Equal(0, steps);
        Assert.Equal(last, new TreeSnapshot(f.Tree).Signature);
    }

    private static void Check(Fixture f, List<string> names)
    {
        var all = f.Tree.AllWindows().ToList();
        Assert.Equal(names.Count, all.Distinct().Count());
        Assert.Equal(all.Count, all.Distinct().Count());
        Assert.NotNull(f.Tree.Focused);
        Assert.True(f.Tree.IsAttached(f.Tree.Focused!));
        foreach (var n in f.Tree.AllNodes())
        {
            foreach (var c in n.Children.Concat(n.Floating)) Assert.Same(n, c.Parent);
            if (n.Kind is NodeKind.Workspace or NodeKind.Container)
            {
                Assert.Equal(n.Children.Count + n.Floating.Count, n.FocusStack.Count);
                Assert.All(n.Children.Concat(n.Floating), c => Assert.Contains(c, n.FocusStack));
                if (n.Children.Count > 0) Assert.Equal(1.0, n.Children.Sum(c => c.Percent), 6);
            }
            if (n.Kind == NodeKind.Container) Assert.NotEmpty(n.Children);
            if (n is { Kind: NodeKind.Workspace, MainLayout: true })
            {
                Assert.True(n.Children.Count <= 3);
                Assert.All(n.Children.Where(c => c.Kind == NodeKind.Container), c => Assert.All(c.Children, w => Assert.Equal(NodeKind.Window, w.Kind)));
                if (n.Children.Count > 0) Assert.Contains(n.MainWindow, n.Children);
            }
        }
    }
}
