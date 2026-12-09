using KeyWin11Lati.Core.Input;
using KeyWin11Lati.Core.Prediction;
using Xunit;

namespace KeyWin11Lati.Tests;

public sealed class WordSuggestionAndSwipeTests
{
    private readonly WordSuggestionEngine _engine = new();

    [Fact]
    public void PrefixSuggestions_FindsAccentedVietnameseFromPlainAsciiAndTelex()
    {
        var khong = _engine.GetPrefixSuggestions("khong", null, SuggestionLanguageMode.Bilingual);
        Assert.Contains("không", khong);

        var duoc = _engine.GetPrefixSuggestions("duoc", null, SuggestionLanguageMode.Bilingual);
        Assert.Contains("được", duoc);

        var telexDuoc = _engine.GetPrefixSuggestions("dduowcj", null, SuggestionLanguageMode.Vietnamese);
        Assert.Contains("được", telexDuoc);

        var tieng = _engine.GetPrefixSuggestions("tieng", null, SuggestionLanguageMode.Bilingual);
        Assert.Contains("tiếng", tieng);
    }

    [Fact]
    public void PrefixSuggestions_FindsEnglishWordsAndRespectsLanguageMode()
    {
        var hello = _engine.GetPrefixSuggestions("hel", null, SuggestionLanguageMode.English);
        Assert.Contains("hello", hello);
        Assert.DoesNotContain(hello, w => w.Any(c => c > 127));

        var bilingual = _engine.GetPrefixSuggestions("ban", null, SuggestionLanguageMode.Bilingual);
        Assert.Contains("bạn", bilingual);
    }

    [Fact]
    public void NextWordPredictions_SuggestsContextualVietnameseAndEnglishWords()
    {
        var afterXin = _engine.GetNextWordPredictions("xin", SuggestionLanguageMode.Bilingual);
        Assert.Contains("chào", afterXin);

        var afterCam = _engine.GetNextWordPredictions("cảm", SuggestionLanguageMode.Bilingual);
        Assert.Contains("ơn", afterCam);

        var afterThank = _engine.GetNextWordPredictions("thank", SuggestionLanguageMode.Bilingual);
        Assert.Contains("you", afterThank);

        var afterGood = _engine.GetNextWordPredictions("good", SuggestionLanguageMode.English);
        Assert.Contains("morning", afterGood);
    }

    [Theory]
    [InlineData("hello", "hello", SuggestionLanguageMode.English)]
    [InlineData("world", "world", SuggestionLanguageMode.English)]
    [InlineData("khong", "không", SuggestionLanguageMode.Vietnamese)]
    [InlineData("tieng", "tiếng", SuggestionLanguageMode.Vietnamese)]
    [InlineData("duoc", "được", SuggestionLanguageMode.Bilingual)]
    [InlineData("chao", "chào", SuggestionLanguageMode.Bilingual)]
    public void SwipeDecoder_DecodesEnglishAndVietnameseGlidePaths(
        string asciiSwipeWord,
        string expectedWord,
        SuggestionLanguageMode mode)
    {
        var path = SwipePathDecoder.BuildIdealPathForWord(asciiSwipeWord);
        var visited = asciiSwipeWord.ToCharArray();

        var decoded = _engine.DecodeSwipe(path, visited, previousWord: null, mode, maxResults: 6);

        Assert.NotEmpty(decoded);
        Assert.Contains(expectedWord, decoded);
    }

    [Fact]
    public void CommitWord_SendsBackspacesThenUnicodePayload()
    {
        var sender = new RecordingSender();
        var engine = new KeyboardInputEngine(sender);

        engine.CommitWord("việt", backspacesToReplace: 4, appendTrailingSpace: true);

        Assert.Equal(4, sender.BackspaceCount);
        Assert.Equal(["việt "], sender.UnicodeTexts);
    }

    private sealed class RecordingSender : IKeyInputSender
    {
        public int BackspaceCount { get; private set; }
        public List<string> UnicodeTexts { get; } = [];

        public void SendKeyDown(ushort virtualKey, ushort scanCode, bool isExtended)
        {
            if (virtualKey == 0x08) BackspaceCount++;
        }

        public void SendKeyUp(ushort virtualKey, ushort scanCode, bool isExtended) { }
        public bool IsKeyToggled(ushort virtualKey) => false;
        public void SendUnicodeText(string text) => UnicodeTexts.Add(text);
    }
}
