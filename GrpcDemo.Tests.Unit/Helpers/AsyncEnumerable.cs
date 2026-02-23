namespace GrpcDemo.Tests.Unit.Helpers;

/// <summary>Helper to turn an IEnumerable into an IAsyncEnumerable for mocking.</summary>
public static class TestAsyncEnumerable
{
    public static async IAsyncEnumerable<T> From<T>(IEnumerable<T> source)
    {
        foreach (var item in source)
        {
            yield return item;
            await Task.Yield(); // simulate async behaviour
        }
    }
}
