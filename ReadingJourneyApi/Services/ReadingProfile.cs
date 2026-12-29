using ReadingJourneyApi.Models.Memgraph.Nodes;

namespace ReadingJourneyApi.Services;

public sealed record ReadingShare(string Name, double Titles, double Books, double Pages, double Milliseconds);
public sealed record GenreShare(ReadingShare Total, ReadingShare[] Children);
public sealed record BookHighlight(string Id, string Title, int Pages, int Readings);
public sealed record ReadingProfile(
    GenreShare[] Genres, ReadingShare[] Authors, ReadingShare[] Lengths, double? MeanLength,
    BookHighlight? Shortest, BookHighlight? Longest, BookHighlight? MostRepeated,
    int FirstReads, int Rereads
);

internal sealed class ProfileAccumulator
{
    private sealed class Volume
    {
        public double Books;
        public double Pages;
        public double Duration;
        public bool CountTitle;
        public HashSet<Guid?> Readings = [];
    }

    private readonly Dictionary<string, Volume> volumes = [];
    private static readonly string[] Bands = ["< 150", "150–299", "300–499", "500–799", "≥ 800", "Unbekannt"];

    public void Add(string id, Guid? cycle, double pages, long duration, double books, bool complete)
    {
        if (!volumes.TryGetValue(id, out Volume? value))
            volumes[id] = value = new();
        value.Pages += pages;
        value.Duration += duration;
        value.Books += books;
        if (pages > 0 || complete)
        {
            value.CountTitle = true;
            value.Readings.Add(cycle);
        }
    }

    private static void Merge(Dictionary<string, ReadingShare> map, string name, Volume v, double weight = 1)
    {
        ReadingShare old = map.GetValueOrDefault(name) ?? new(name, 0, 0, 0, 0);
        map[name] = new(old.Name, old.Titles + (v.CountTitle ? weight : 0),
            old.Books + v.Books * weight, old.Pages + v.Pages * weight, old.Milliseconds + v.Duration * weight);
    }

    public ReadingProfile Result(Dictionary<string, LibraryItem> books, HashSet<Guid> repeats)
    {
        var comparer = StringComparer.OrdinalIgnoreCase;
        Dictionary<string, ReadingShare> genres = new(comparer);
        Dictionary<string, Dictionary<string, ReadingShare>> children = new(comparer);
        Dictionary<string, ReadingShare> authors = new(comparer);
        Dictionary<string, ReadingShare> lengths = [];
        List<BookHighlight> titles = [];
        int firstReads = 0, rereads = 0;

        foreach ((string id, Volume v) in volumes)
        {
            books.TryGetValue(id, out LibraryItem? book);
            int pages = book?.TotalPages ?? 0;
            int band = pages switch { <= 0 => 5, < 150 => 0, < 300 => 1, < 500 => 2, < 800 => 3, _ => 4 };
            Merge(lengths, Bands[band], v);
            if (v.CountTitle)
            {
                int repeated = v.Readings.Count(x => x.HasValue && repeats.Contains(x.Value));
                firstReads += v.Readings.Count - repeated;
                rereads += repeated;
                titles.Add(new(id, string.IsNullOrWhiteSpace(book?.Title) ? id : book.Title, pages, repeated));
            }

            foreach (string author in (book?.Authors ?? []).Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x.Trim()).Distinct(comparer).DefaultIfEmpty("Unbekannt"))
                Merge(authors, author, v);

            // Equal weight per main genre, then divide that weight among its distinct paths.
            var groups = (book?.Categories ?? [])
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x.Split(['/', '>'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                .Where(x => x.Length > 0)
                .DefaultIfEmpty(["Ohne Genre"])
                .GroupBy(x => x[0], comparer).ToArray();
            foreach (var group in groups)
            {
                double weight = 1d / groups.Length;
                Merge(genres, group.Key, v, weight);
                if (!children.TryGetValue(group.Key, out var sub))
                    children[group.Key] = sub = new(comparer);
                string[] paths = group.Where(x => x.Length > 1)
                    .Select(x => string.Join(" / ", x.Skip(1)))
                    .Distinct(comparer).DefaultIfEmpty("Ohne Untergenre").ToArray();
                foreach (string path in paths)
                    Merge(sub, path, v, weight / paths.Length);
            }
        }

        BookHighlight[] known = titles.Where(x => x.Pages > 0).OrderBy(x => x.Pages).ToArray();
        return new(
            genres.Values.Select(x => new GenreShare(x, children[x.Name].Values.ToArray())).ToArray(),
            authors.Values.ToArray(), Bands.Where(lengths.ContainsKey).Select(x => lengths[x]).ToArray(),
            known.Length > 0 ? known.Average(x => x.Pages) : null,
            known.FirstOrDefault(), known.LastOrDefault(), titles.Where(x => x.Readings > 0).MaxBy(x => x.Readings),
            firstReads, rereads
        );
    }
}
