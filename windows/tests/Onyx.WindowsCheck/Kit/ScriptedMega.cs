using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Onyx.Core;

namespace Onyx.WindowsCheck;

/// <summary>A Mega that does what the story says. It keeps what it was told, and ends when it is stopped.</summary>
internal sealed class ScriptedMega
{
    private readonly Channel<MegaNews> next = Channel.CreateUnbounded<MegaNews>();
    private readonly List<string> tasks = new(), added = new(), systems = new();
    private int ended;
    public IReadOnlyList<string> Tasks { get { lock (tasks) return tasks.ToList(); } }
    public IReadOnlyList<string> Added { get { lock (tasks) return added.ToList(); } }
    public IReadOnlyList<string> Systems { get { lock (tasks) return systems.ToList(); } }
    /// <summary>How many workers were cancelled.</summary>
    public int Ended => ended;

    public void Does(MegaDid did, string what = "") => next.Writer.TryWrite(new(did, what));
    public void Fails(string why) => next.Writer.TryWrite(new((MegaDid)99, why));

    public IMega Make(string system) { lock (tasks) systems.Add(system); return new Worker(this); }

    private sealed class Worker(ScriptedMega all) : IMega
    {
        public void Add(string words) { lock (all.tasks) all.added.Add(words); }

        public async IAsyncEnumerable<MegaNews> Work(string before, string said, [EnumeratorCancellation] CancellationToken token)
        {
            lock (all.tasks) all.tasks.Add(before + said);
            using var _ = token.Register(() => Interlocked.Increment(ref all.ended));
            while (true)
            {
                var news = await all.next.Reader.ReadAsync(token).ConfigureAwait(false);
                if ((int)news.Did == 99) throw new BrainError(news.What);
                yield return news;
                if (news.Did == MegaDid.Done) yield break;
            }
        }
    }
}
