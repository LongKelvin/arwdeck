// Fills in the text embeddings of the prompt file, so the app needs no text model.
//   dotnet run --project tools/promptgen [prompt file] [models dir]
// Defaults: src/ArwDeck.Ai/Prompts/clip-prompts.json and models/clip-vit-b32 (tools/fetch-models.ps1 -Dev fetches the text model).
using ArwDeck.Ai;
using ArwDeck.Core;

var root = FindRepoRoot();
var promptPath = args.Length > 0 ? args[0] : Path.Combine(root, "src", "ArwDeck.Ai", "Prompts", PromptBank.FileName);
var modelDir = args.Length > 1 ? args[1] : Path.Combine(root, "models", ClipModelOptions.Family);

var options = new ClipModelOptions { Directory = modelDir };
if (!File.Exists(options.TextPath)) { Console.Error.WriteLine($"Text model missing: {options.TextPath}\nRun tools/fetch-models.ps1 -Dev first."); return 1; }

var file = PromptFile.Load(promptPath);
using var text = new ClipTextEmbedder(options);
foreach (var (category, labels) in file.Categories)
    foreach (var label in labels)
    {
        label.SetVector(VectorMath.MeanDirection(text.Embed(label.Prompts)));
        Console.WriteLine($"{category,-8} {label.Label,-14} {label.Prompts.Count} prompts");
    }
file.Model = ClipModelOptions.Family;
file.Save(promptPath);
Console.WriteLine($"Wrote {promptPath}");
return 0;

static string FindRepoRoot()
{
    for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
        if (File.Exists(Path.Combine(d.FullName, "ArwDeck.sln"))) return d.FullName;
    return Directory.GetCurrentDirectory();
}
