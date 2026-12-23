using System.Diagnostics;
using System.Text;

namespace ReadingJourneyApi.Helpers;

public static class ErrorLog
{
    // Driver exceptions may embed query arguments, user data or connection strings.
    // Preserve the actual throw sites, including nested failures, without dumping values.
    public static string Stack(Exception exception)
    {
        StringBuilder result = new();
        Append(exception, result);
        return result.ToString();
    }

    private static void Append(Exception error, StringBuilder result)
    {
        result.AppendLine(error.GetType().FullName);
        result.AppendLine(new StackTrace(error, true).ToString());
        if (error is AggregateException aggregate)
        {
            foreach (Exception child in aggregate.InnerExceptions)
            {
                Append(child, result);
            }
        }
        else if (error.InnerException is { } inner)
        {
            Append(inner, result);
        }
    }
}
