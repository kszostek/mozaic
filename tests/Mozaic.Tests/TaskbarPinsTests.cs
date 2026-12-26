using Mozaic.Core.Config;

namespace Mozaic.Tests;

public class TaskbarPinsTests
{
    private static byte[] Blob(params byte[][] items) =>
        items.SelectMany(i => new byte[] { 0 }.Concat(BitConverter.GetBytes(i.Length)).Concat(i)).Append((byte)0xFF).ToArray();

    [Fact]
    public void SplitsTheRegistryValue()
    {
        var blob = Blob(new byte[] { 4, 0, 1, 2, 0, 0 }, new byte[] { 3, 0, 9, 0, 0 });
        Assert.Equal(new[] { (5, 6), (16, 5) }, TaskbarPins.Split(blob));
    }

    [Fact]
    public void DamagedRegistryValuesAreCutShort()
    {
        Assert.Empty(TaskbarPins.Split(Array.Empty<byte>()));
        Assert.Empty(TaskbarPins.Split(new byte[] { 0xFF }));
        var good = Blob(new byte[] { 4, 0, 1, 2, 0, 0 });
        // A second entry that claims to be longer than the value, or negative.
        Assert.Single(TaskbarPins.Split(good[..^1].Concat(new byte[] { 0, 0xFF, 0xFF, 0, 0, 1, 2 }).ToArray()));
        Assert.Single(TaskbarPins.Split(good[..^1].Concat(new byte[] { 0, 0xFF, 0xFF, 0xFF, 0xFF, 1, 2 }).ToArray()));
    }

    [Fact]
    public void ShortcutsOfTheTaskbarAreCopiedNextToTheConfig()
    {
        var dir = Path.Combine(Path.GetTempPath(), "mozaic-pins-" + Guid.NewGuid().ToString("N"));
        try
        {
            var pinned = Path.Combine(dir, "User Pinned", "TaskBar");
            Directory.CreateDirectory(pinned);
            var link = Path.Combine(pinned, "My app.lnk");
            File.WriteAllText(link, "link");
            var config = Path.Combine(dir, "cfg", "config");
            Directory.CreateDirectory(Path.GetDirectoryName(config)!);

            var line = TaskbarPins.ToConfigValue("My \"app\"", link, config);
            Assert.Equal("\"dock\\My app.lnk\" \"My app\"", line);

            var pin = Assert.Single(ConfigParser.Parse("dock {\npin " + line + "\n}").Dock.Pins);
            Assert.Equal("My app", pin.Name);
            Assert.Equal("link", File.ReadAllText(TaskbarPins.Resolve(pin.Target, config)));
            // Written again (another pin moved): the relative path stays as it is.
            Assert.Equal(line, TaskbarPins.ToConfigValue(pin.Name!, pin.Target, config));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void StoreAppsAndProgramsKeepTheirTarget()
    {
        const string app = @"shell:AppsFolder\Vendor.App_123!App", exe = @"C:\Program Files\App\app.exe";
        Assert.Equal($"\"{app}\" \"App\"", TaskbarPins.ToConfigValue("App", app, @"C:\cfg\config"));
        Assert.Equal($"\"{exe}\" \"App\"", TaskbarPins.ToConfigValue("App", exe, @"C:\cfg\config"));
        Assert.Equal(app, TaskbarPins.Resolve(app, @"C:\cfg\config"));
        Assert.Equal(exe, TaskbarPins.Resolve(exe, @"C:\cfg\config"));
    }
}
