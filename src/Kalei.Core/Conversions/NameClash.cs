namespace Kalei.Core.Conversions;

/// <summary>What the user may answer to a name clash. Replace does not exist: nothing is ever overwritten (S4).</summary>
public enum ClashAnswer
{
    /// <summary>Convert and save under the next free name, <c>name (1).ext</c>.</summary>
    KeepBoth,

    /// <summary>Convert nothing. The file is reported as skipped, "clash declined".</summary>
    Skip,
}

/// <summary>The question of one clash. It carries names for the user to read; they never reach a log (S10).</summary>
/// <param name="OutputName">The name that is taken, without its folder.</param>
/// <param name="Folder">The Output folder where it is taken.</param>
/// <param name="MoreFiles">True when more files of this Batch come after this one: only then "Apply to all" means something.</param>
public sealed record ClashQuestion(string OutputName, string Folder, bool MoreFiles);

public sealed record ClashReply(ClashAnswer Answer, bool ApplyToAll);

/// <summary>
/// "Ask every time" for one run (a single file now, one Batch in ticket 14a). The caller makes one rule per run and drops it at the end,
/// so "Apply to all" covers that run only and is never stored. Without a rule the Conversion renames automatically.
/// </summary>
public sealed class ClashRule(Func<ClashQuestion, CancellationToken, Task<ClashReply>> ask)
{
    private ClashAnswer? _forAll;

    /// <summary>How many files of the run come after the one being converted; the caller keeps it up to date.</summary>
    public int Remaining { get; set; }

    /// <summary>The answer for this clash: the one given to "Apply to all", or the user's. Throws <see cref="OperationCanceledException"/> if the token is cancelled while asking.</summary>
    internal async Task<ClashAnswer> DecideAsync(string outputName, string folder, CancellationToken cancellationToken)
    {
        if (_forAll is { } answer)
        {
            return answer;
        }

        var reply = await ask(new ClashQuestion(outputName, folder, Remaining > 0), cancellationToken).ConfigureAwait(false);
        if (reply.ApplyToAll)
        {
            _forAll = reply.Answer;
        }

        return reply.Answer;
    }
}
