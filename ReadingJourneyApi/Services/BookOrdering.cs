using System.Globalization;
using ReadingJourneyApi.Enums;
using ReadingJourneyApi.Interfaces.Models;

namespace ReadingJourneyApi.Services;

internal static class BookOrdering
{
    private static readonly StringComparer TextComparer =
        StringComparer.Create(CultureInfo.GetCultureInfo("de-DE"), true);

    private static Func<IBookDetails, string?>? TextKey(string? field) =>
        field switch
        {
            "language" => book => book.Language,
            "title" => book => book.Title,
            "subtitle" => book => book.Subtitle,
            "author" => book => book.Authors.FirstOrDefault(),
            "publisher" => book => book.Publisher,
            "subject" => book => book.Categories.FirstOrDefault(),
            "isbn" => book => book.ISBN13 ?? book.ISBN10,
            "publishedDate" => book => book.PublishedDate,
            _ => null,
        };

    public static bool Handles(string? field) => field == "status" || TextKey(field) != null;

    public static List<T> Sort<T>(List<T> books, string? field, bool ascending)
        where T : IBookDetails, IBookUserData
    {
        if (field == "status")
        {
            return ByValue(books, book => book.Status ?? EReadingStatus.UNREAD, ascending);
        }

        Func<IBookDetails, string?>? key = TextKey(field);
        if (key == null)
        {
            return books;
        }

        return ByValue(
            books,
            book => key(book)?.Trim() is { Length: > 0 } value ? value : null,
            ascending,
            TextComparer
        );
    }

    public static List<T> ByValue<T, TKey>(
        List<T> books,
        Func<T, TKey> key,
        bool ascending,
        IComparer<TKey>? comparer = null
    )
        where T : IBookDetails
    {
        var rows = books
            .Select(book => new { Book = book, Value = key(book) })
            .OrderBy(row => row.Value == null);
        return (ascending
                ? rows.ThenBy(row => row.Value, comparer)
                : rows.ThenByDescending(row => row.Value, comparer))
            .ThenBy(row => row.Book.Id, StringComparer.Ordinal)
            .Select(row => row.Book)
            .ToList();
    }
}
