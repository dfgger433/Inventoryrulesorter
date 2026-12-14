using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;

namespace InventoryRuleSorter.Tests;

/// <summary>Checks the bundled asset layout and the image sources offered to Unity.</summary>
[TestClass]
public sealed class MaterialScreenTests
{
    private static readonly string Packs = Path.Combine(AppContext.BaseDirectory, "resourcepacks");
    private const string ContainerScreen = "assets/inventorycontainersorter/screens/containers/container.json";
    private const string ContainerIcon = "assets/inventorycontainersorter/textures/gui/container/upgrade_sorting.png";
    private const string ScrollbarAtlas = "assets/inventoryrulesorter/textures/gui/editor/scrollbar.png";
    private static readonly string[] ScrollbarFrames = { "scrollTrack", "scrollThumb" };

    /// <summary>The dropdown keeps a default choice even with missing or malformed packs.</summary>
    [TestMethod]
    public void StyleCatalogResolvesNamesAndOrdersDefaultFirst()
    {
        var shipped = MaterialScreen.Discover(Packs, message => Assert.Fail(message));
        Assert.AreEqual("default", shipped[0].Id);
        Assert.AreEqual("Modernity 亮色", shipped[0].Name("zh_cn"));
        Assert.AreEqual("Modernity Dark", shipped.Single(x => x.Id == "modernity_dark").Name("en_us"));
        Assert.AreEqual("Modernity Light", shipped[0].Name("fr_fr"));
        var temp = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "styles-" + Guid.NewGuid().ToString("N")));
        try
        {
            Add("broken", "{");
            Add("a", "{\"name\":\"A\"}");
            Add("bad.id", "{\"name\":\"Invalid directory\"}");
            Add("z", "{\"name\":{\"zh_cn\":\"末尾\",\"fr-FR\":\"Dernier\"}}");
            var styles = MaterialScreen.Discover(temp.FullName, null);
            CollectionAssert.AreEqual(new[] { "default", "a", "z" }, styles.Select(x => x.Id).ToArray());
            Assert.AreEqual("A", styles[1].Name("zh_cn"));
            Assert.AreEqual("末尾", styles[2].Name("zh_cn"));
            Assert.AreEqual("Dernier", styles[2].Name("fr_fr"));
            Assert.AreEqual("z", styles[2].Name("en_us"));
        }
        finally { temp.Delete(true); }

        void Add(string name, string json) => File.WriteAllText(Path.Combine(temp.CreateSubdirectory(name).FullName, "pack.json"), json);
    }

    /// <summary>Only the two intended files are read, and a missing JAR allows fallback.</summary>
    [TestMethod]
    public void LocalModIconsAreLoadedIndependentlyWithoutExtraction()
    {
        var temp = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "icons-" + Guid.NewGuid().ToString("N")));
        try
        {
            string path = Path.Combine(temp.FullName, "icons.jar");
            Assert.IsNull(BogoIcons.Read(path, null).Settings);
            byte[] settings = File.ReadAllBytes(Path.Combine(Packs, "default", ContainerIcon));
            byte[] sort = File.ReadAllBytes(Path.Combine(Packs, "default", "assets/inventoryrulesorter/textures/gui/editor/controls.png"));
            using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
            {
                using (var item = zip.CreateEntry("assets/bogosorter/textures/gui/settings.png").Open()) item.Write(settings);
                using (var item = zip.CreateEntry("assets/bogosorter/textures/gui/sort.png").Open()) item.Write(sort);
                zip.CreateEntry("unused.png");
            }
            var icons = BogoIcons.Read(path, message => Assert.Fail(message));
            CollectionAssert.AreEqual(settings, icons.Settings);
            CollectionAssert.AreEqual(sort, icons.Sort);
            Assert.AreEqual(1, temp.GetFileSystemInfos().Length);
            File.WriteAllText(path, "Not an archive");
            Assert.IsNull(BogoIcons.Read(path, null).Sort);
        }
        finally { temp.Delete(true); }
    }

    /// <summary>Both mods own their sortIcon and every bundled crop fits its own pack's PNG.</summary>
    /// <param name="id">Bundled pack folder.</param>
    [TestMethod]
    [DataRow("default")]
    [DataRow("modernity_dark")]
    public void BundledScreensUseSeparateLowercaseAssets(string id)
    {
        string pack = Path.Combine(Packs, id);
        string assets = Path.Combine(pack, "assets");
        CollectionAssert.AreEquivalent(new[] { "inventoryrulesorter", "inventorycontainersorter" },
            Directory.GetDirectories(assets).Select(Path.GetFileName).ToArray());
        foreach (string path in Directory.EnumerateFiles(assets, "*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(assets, path).Replace('\\', '/');
            StringAssert.Matches(relative, new Regex(@"\A[a-z][a-z0-9_]{1,63}/(?:screens/[a-z0-9_./-]+\.json|textures/gui/[a-z0-9_./-]+\.png|notice\.txt)\z"));
        }

        var editor = MaterialScreen.Editor(Packs, id, message => Assert.Fail(message));
        CheckImages(editor, "assets/inventoryrulesorter/screens/editors/rule_editor.json",
            "assets/inventoryrulesorter/textures/gui/editor/controls.png");
        CheckImages(MaterialScreen.Container(Packs, id, message => Assert.Fail(message)), ContainerScreen, ContainerIcon);
        foreach (string key in new[] { "closeIcon", "arrowUp", "arrowDown", "sortIcon" })
            Assert.IsTrue(editor.Sources(key).First().Mask, key);
        foreach (var phase in Enum.GetValues<ButtonPhase>())
            Assert.IsTrue(editor.Sources(ButtonVisual.Frame(phase, false, false)).First().Border > 0);
        Assert.AreEqual(18, editor.Sources("buttonPressed").First().Height);
        var track = editor.Sources("scrollTrack").First();
        var thumb = editor.Sources("scrollThumb").First();
        Assert.AreEqual((16, 22, 4, 3), (track.Width, track.Height, track.Border, track.BorderY));
        Assert.AreEqual((12, 18, 2, 2), (thumb.Width, thumb.Height, thumb.Border, thumb.BorderY));
        Assert.IsFalse(editor.Sources("scrollThumbHover").Any());
        Assert.IsFalse(editor.Sources("scrollThumbPressed").Any());

        void CheckImages(MaterialScreen screen, string definition, string texture)
        {
            var images = (JObject)JObject.Parse(File.ReadAllText(Path.Combine(pack, definition)))["images"]!;
            Assert.IsNotNull(images["sortIcon"]);
            if (definition != ContainerScreen)
                foreach (string key in ScrollbarFrames) Assert.IsNotNull(images[key], key);
            foreach (var entry in images.Properties())
            {
                var source = screen.Sources(entry.Name).First();
                string expected = ScrollbarFrames.Contains(entry.Name) ? ScrollbarAtlas : texture;
                Assert.AreEqual(expected, Path.GetRelativePath(pack, source.Path).Replace('\\', '/'), entry.Name);
                byte[] png = File.ReadAllBytes(Path.Combine(pack, expected));
                Assert.IsTrue(png.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }));
                int width = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16));
                int height = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20));
                Assert.IsTrue(source.Fits(width, height), entry.Name);
            }
        }
    }

    /// <summary>A legacy pack can omit the icon, replace only the PNG, or supply its own crop.</summary>
    [TestMethod]
    public void ContainerOverridesStayInsideTheirNamespaceAndFallBackIndependently()
    {
        var temp = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "packs-" + Guid.NewGuid().ToString("N")));
        try { CheckOverrides(temp.FullName); }
        finally { temp.Delete(recursive: true); }
    }

    private static void CheckOverrides(string root)
    {
        string original = Copy("default", ContainerIcon);
        Copy("default", ContainerScreen);
        Copy("default", "pack.json");
        Copy("custom", "pack.json");
        Assert.AreEqual(original, Path.GetFullPath(Sources().First(image => File.Exists(image.Path)).Path));
        string replacement = Copy("custom", ContainerIcon);
        Assert.AreEqual(replacement, Path.GetFullPath(Sources().First().Path));
        Assert.IsFalse(Sources().First().Mask, "Preserve the colors in legacy PNG-only overrides.");
        Assert.IsTrue(Sources().Last().Mask, "Fallback uses the default mask with state-dependent tint.");
        string screen = Copy("custom", ContainerScreen);
        var doc = JObject.Parse(File.ReadAllText(screen));
        var icon = (JObject)doc["images"]!["sortIcon"]!;
        icon["srcRect"] = new JArray(1, 0, 16, 16);
        File.WriteAllText(screen, doc.ToString());
        Assert.AreEqual(original, Path.GetFullPath(Sources().First(image => image.Fits(16, 16)).Path));
        icon["srcRect"] = new JArray(0, 0, 16, 16);
        foreach (var invalid in new[] { "inventoryrulesorter:textures/gui/editor/controls.png",
            "inventorycontainersorter:textures/gui/../other.png", "inventorycontainersorter:textures/gui/Bad.png" })
        {
            icon["texture"] = invalid;
            File.WriteAllText(screen, doc.ToString());
            Assert.AreEqual(original, Path.GetFullPath(Sources().Single().Path), invalid);
        }
        File.WriteAllText(screen, "{");
        Assert.AreEqual(original, Path.GetFullPath(Sources().Single().Path));
        Assert.AreEqual(original, Path.GetFullPath(MaterialScreen.Container(root, "../custom", null).Sources("sortIcon").Single().Path));

        MaterialScreen.Image[] Sources() => MaterialScreen.Container(root, "custom", null).Sources("sortIcon").ToArray();
        string Copy(string id, string file)
        {
            string path = Path.GetFullPath(Path.Combine(root, id, file));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.Copy(Path.Combine(Packs, "default", file), path);
            return path;
        }
    }
}
