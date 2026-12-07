using System.Text.Json.Nodes;
using Xunit;

namespace Automation.Tests;

public sealed class ClaudeMarketplaceTests
{
    [Fact]
    public void SettingsRegisterAndEnableRepoLocalMarketplace()
    {
        string repoRoot = Program.ResolveRepoRoot();
        string marketplaceName = ReadRequiredName(repoRoot, ".claude-plugin/marketplace.json");
        string pluginName = ReadRequiredName(repoRoot, ".agents/.claude-plugin/plugin.json");
        string pluginId = $"{pluginName}@{marketplaceName}";

        JsonObject settings = ReadJsonObject(repoRoot, ".claude/settings.json");

        JsonObject? marketplaces = settings["extraKnownMarketplaces"] as JsonObject;
        Assert.NotNull(marketplaces);

        JsonObject? marketplace = marketplaces[marketplaceName] as JsonObject;
        Assert.NotNull(marketplace);

        JsonObject? source = marketplace["source"] as JsonObject;
        Assert.NotNull(source);
        Assert.Equal("directory", source["source"]?.GetValue<string>());
        Assert.Equal(".", source["path"]?.GetValue<string>());

        JsonObject? enabledPlugins = settings["enabledPlugins"] as JsonObject;
        Assert.NotNull(enabledPlugins);
        JsonNode? enabledNode = enabledPlugins[pluginId];
        Assert.NotNull(enabledNode);
        Assert.True(enabledNode.GetValue<bool>());
    }

    [Fact]
    public void MarketplacePointsDirectlyToAgentsTree()
    {
        string repoRoot = Program.ResolveRepoRoot();
        JsonObject marketplace = ReadJsonObject(repoRoot, ".claude-plugin/marketplace.json");
        string marketplaceName = ReadRequiredName(marketplace, ".claude-plugin/marketplace.json");
        string pluginName = ReadRequiredName(repoRoot, ".agents/.claude-plugin/plugin.json");

        Assert.False(string.IsNullOrWhiteSpace(marketplaceName));

        JsonArray? plugins = marketplace["plugins"] as JsonArray;
        Assert.NotNull(plugins);

        List<JsonObject> matching = new List<JsonObject>();
        foreach (JsonNode? item in plugins)
        {
            if (item is JsonObject obj && string.Equals(obj["name"]?.GetValue<string>(), pluginName, StringComparison.Ordinal))
            {
                matching.Add(obj);
            }
        }

        Assert.Single(matching);
        Assert.Equal("./.agents", matching[0]["source"]?.GetValue<string>());

        string skillsDir = Path.Combine(repoRoot, ".agents", "skills");
        Assert.True(Directory.Exists(skillsDir), $"plugin の source 直下に skills ディレクトリが必要: {skillsDir}");
    }

    private static string ReadRequiredName(string repoRoot, string relativePath)
    {
        JsonObject obj = ReadJsonObject(repoRoot, relativePath);
        return ReadRequiredName(obj, relativePath);
    }

    private static string ReadRequiredName(JsonObject obj, string relativePath)
    {
        string? name = obj["name"]?.GetValue<string>();
        Assert.False(string.IsNullOrWhiteSpace(name), $"{relativePath} に空でない name が必要");
        return name!;
    }

    private static JsonObject ReadJsonObject(string repoRoot, string relativePath)
    {
        string fullPath = Path.Combine(repoRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Assert.True(File.Exists(fullPath), $"必須の Claude 宣言ファイルが無い: {relativePath}");

        string content = File.ReadAllText(fullPath);
        JsonNode? node = JsonNode.Parse(content);
        JsonObject? obj = node as JsonObject;
        Assert.NotNull(obj);
        return obj;
    }
}
