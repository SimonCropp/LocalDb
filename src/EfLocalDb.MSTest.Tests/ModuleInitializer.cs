using System.Text.RegularExpressions;

public static class ModuleInitializer
{
    [ModuleInitializer]
    public static void Initialize()
    {
        VerifierSettings.AddExtraSettings(_ => _.OmitTrailingIndentSpace = true);
        VerifierSettings.Inline(maxLines: 10, applyMaxLinesToExisting: true);
        VerifierSettings.InitializePlugins();
        // AiCliDetector.Prefix ("chatbot_") is prepended to the LocalDb instance name when
        // running under an AI CLI (e.g. Claude Code). Scrub it so snapshots that capture the
        // instance name / DataSource are stable regardless of environment. No-op otherwise.
        VerifierSettings.ScrubReplace("chatbot_", "");
        // A suffix is appended to that name when running in a linked git worktree.
        VerifierSettings.ScrubLinesWithReplace(_ => Regex.Replace(_, "_worktree_[0-9A-F]{8}", ""));
        LocalDbLogging.EnableVerbose();
        LocalDbSettings.ConnectionBuilder(_ => _.ConnectTimeout = 300);
        LocalDbTestBase<TheDbContext>.Initialize();
    }
}
