using System.Text;
using Folio.BridgeGen;

// Usage: Folio.BridgeGen <bridge.schema.json> <output directory>
// Normally run through `pnpm --dir src/Folio.Web run gen:bridge` (src/Folio.Web/src/bridge/README.md).
if (args.Length != 2)
{
    Console.Error.WriteLine("Usage: Folio.BridgeGen <bridge.schema.json> <output directory>");
    return 2;
}

string schemaPath = Path.GetFullPath(args[0]);
string outputDirectory = Path.GetFullPath(args[1]);

try
{
    SchemaModel model = SchemaReader.Read(File.ReadAllText(schemaPath, Encoding.UTF8));
    IReadOnlyDictionary<string, string> files = CSharpEmitter.Emit(model);

    Directory.CreateDirectory(outputDirectory);
    foreach (string stale in Directory.GetFiles(outputDirectory, "*.g.cs"))
    {
        if (!files.ContainsKey(Path.GetFileName(stale)))
        {
            File.Delete(stale);
            Console.WriteLine($"Folio.BridgeGen: deleted stale {stale}");
        }
    }

    var utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
    foreach ((string name, string content) in files)
    {
        File.WriteAllText(Path.Combine(outputDirectory, name), content, utf8NoBom);
    }

    Console.WriteLine(
        $"Folio.BridgeGen: {model.Records.Count} records, {model.Enums.Count} enums, " +
        $"{model.Messages.Count} messages -> {outputDirectory}");
    return 0;
}
catch (BridgeGenException e)
{
    Console.Error.WriteLine($"Folio.BridgeGen: {e.Message}");
    return 1;
}
