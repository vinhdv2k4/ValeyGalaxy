using System.Reflection;
using System.Text.RegularExpressions;

/// <summary>
/// Errors the client acts on travel as stable codes next to the Vietnamese text (ApiError.Code),
/// so translating a message can never change what the game does.
/// </summary>
public sealed class ErrorCodeTests
{
    private static readonly Regex Vietnamese = new("[àáảãạăằắẳẵặâầấẩẫậèéẻẽẹêềếểễệìíỉĩịòóỏõọôồốổỗộơờớởỡợùúủũụưừứửữựỳýỷỹỵđ]",
        RegexOptions.IgnoreCase);

    private static Dictionary<string, string> Constants(Type type) => type
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(field => field.IsLiteral && field.FieldType == typeof(string))
        .ToDictionary(field => field.Name, field => (string)field.GetRawConstantValue()!);

    [Fact]
    public void EveryCodedMessageIsVietnameseAndHasItsOwnCode()
    {
        var messages = Constants(typeof(GameErrors)).Values.Append(FarmerNames.TakenMessage).ToArray();
        var codes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var message in messages)
        {
            Assert.Matches(Vietnamese, message);
            var code = new ApiError(message).Code;
            Assert.False(string.IsNullOrEmpty(code), message);
            Assert.True(codes.Add(code!), $"Two messages share the code {code}.");
        }
        Assert.Equal(Constants(typeof(GameErrors.Codes)).Count, codes.Count);
        // A message the client only shows carries no code.
        Assert.Null(new ApiError("Hãy lại gần hơn.").Code);
    }

    [Fact]
    public void ClientKnowsEveryServerCodeByTheSameValue()
    {
        var source = File.ReadAllText(Path.Combine(FindProjectRoot(), "Assets", "Scripts", "Runtime", "ApiErrorCodes.cs"));
        var client = Regex.Matches(source, @"public const string (\w+) = ""([^""]+)"";")
            .ToDictionary(match => match.Groups[1].Value, match => match.Groups[2].Value);
        foreach (var (name, code) in Constants(typeof(GameErrors.Codes)))
        {
            Assert.True(client.TryGetValue(name, out var value), $"ApiErrorCodes.{name} is missing in the client.");
            Assert.Equal(code, value);
        }
    }

    private static string FindProjectRoot()
    {
        foreach (string start in new[] { AppContext.BaseDirectory, SourceDirectory() })
        for (var directory = new DirectoryInfo(start); directory != null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "Assets", "Scripts", "Runtime", "ApiErrorCodes.cs")))
                return directory.FullName;
        throw new DirectoryNotFoundException("Unity project root not found.");
    }

    private static string SourceDirectory([System.Runtime.CompilerServices.CallerFilePath] string path = "") =>
        Path.GetDirectoryName(path) ?? "";
}
