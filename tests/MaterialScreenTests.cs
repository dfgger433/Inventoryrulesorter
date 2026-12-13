using System;
using System.Buffers.Binary;
using System.IO;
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

        CheckImages(MaterialScreen.Editor(Packs, id, message => Assert.Fail(message)), "assets/inventoryrulesorter/screens/editors/rule_editor.json",
            "assets/inventoryrulesorter/textures/gui/editor/controls.png");
        CheckImages(MaterialScreen.Container(Packs, id, message => Assert.Fail(message)), ContainerScreen, ContainerIcon);

        void CheckImages(MaterialScreen screen, string definition, string texture)
        {
            var images = (JObject)JObject.Parse(File.ReadAllText(Path.Combine(pack, definition)))["images"]!;
            Assert.IsNotNull(images["sortIcon"]);
            byte[] png = File.ReadAllBytes(Path.Combine(pack, texture));
            Assert.IsTrue(png.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }));
            int width = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16));
            int height = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20));
            foreach (var entry in images.Properties())
            {
                var source = screen.Sources(entry.Name).First();
                Assert.AreEqual(texture, Path.GetRelativePath(pack, source.Path).Replace('\\', '/'), entry.Name);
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
