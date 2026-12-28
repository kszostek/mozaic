using Mozaic.Core;
using Mozaic.Platform;

namespace Mozaic.UI;

/// <summary>Renders the blurred wallpaper behind glass panels in the background, again only when something changed.</summary>
internal sealed class BackdropLoader(WindowManager wm)
{
    private string _key = "";

    public void Update(List<(Node Output, Rect Area)> panels, Action<Node, Backdrop> ready)
    {
        if (panels.Count == 0) return;
        var places = panels.Select(p => (p.Output, Monitor: p.Output.OutputRect, p.Area)).ToList();
        var screen = wm.Tree.Outputs.Select(o => o.OutputRect).Aggregate((a, b) =>
            new Rect(Math.Min(a.Left, b.Left), Math.Min(a.Top, b.Top), Math.Max(a.Right, b.Right), Math.Max(a.Bottom, b.Bottom)));
        var oldKey = _key;
        ShellApps.Post(() =>
        {
            var pictures = new List<(Node, Backdrop)>();
            var sources = places.Select(p => Wallpaper.Find(p.Monitor)).ToList();
            var key = string.Join('|', places.Zip(sources, (p, s) => $"{p.Area};{s}"));
            if (key == oldKey) return;
            for (int i = 0; i < places.Count; i++)
                pictures.Add((places[i].Output, Wallpaper.Render(sources[i]!, places[i].Monitor, screen, places[i].Area, 4, blur: true)));
            Dispatcher.Post(() =>
            {
                _key = key;
                foreach (var (o, picture) in pictures) ready(o, picture);
            });
        });
    }
}
