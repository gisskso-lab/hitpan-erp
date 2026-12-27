using HitPan.Web.Models;

namespace HitPan.Web.Services;

/// <summary>쪽으로 나눠 주는 목록을 끝까지 받는다. 엑셀처럼 전체가 있어야 하는 곳에서 쓴다(2026-12-27 · DF-E-243-⑵ · 세부는 비공개).</summary>
/// <remarks>
/// 다 받았다고 말할 수 있을 때만 성공이다. 하나라도 어긋나면 받은 만큼을 돌려주지 않고 실패로 알린다.
/// Blazor 에 기대지 않는 순수 C# 이라 시험이 그대로 불러 잰다.
/// </remarks>
public static class PagedFetchAll
{
    /// <summary>한 번에 달라고 하는 줄 수.</summary>
    public const int PageSize = 500;

    /// <summary>엑셀 하나에 담는 줄 수 상한. 서버 <c>GridExportController.MaxRows</c> 와 같은 수다.</summary>
    public const int MaxRows = 100_000;

    public const string IncompleteText = "전체 자료를 다 받지 못해 엑셀을 만들지 않았습니다. 다시 시도해 주세요.";

    /// <summary>다시 눌러도 안 되는 경우라 「다시 시도」를 권하지 않는다.</summary>
    public static string TooManyText(int total) =>
        $"자료가 {total:N0}건으로 너무 많아 엑셀을 만들 수 없습니다. 한 번에 {MaxRows:N0}건까지 만들 수 있습니다.";

    /// <param name="Error">실패일 때 화면에 보일 글. 성공이면 null.</param>
    public sealed record Result<T>(List<T> Items, string? Error)
    {
        public bool Ok => Error is null;
    }

    /// <param name="loadPage">(쪽 번호 1부터, 쪽 크기) → 받았는지와 그 쪽.</param>
    /// <param name="idOf">줄의 번호. 같은 번호가 두 번 나오면 실패다.</param>
    public static async Task<Result<T>> GetAsync<T>(
        Func<int, int, Task<LoadResultModel<PagedResponse<T>>>> loadPage,
        Func<T, string?> idOf)
    {
        var rows = new List<T>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var total = 0;

        for (var page = 1; page == 1 || (page - 1) * PageSize < total; page++)
        {
            var loaded = await loadPage(page, PageSize);
            if (!loaded.Ok || loaded.Data.Items is null) return Incomplete<T>();

            if (page == 1)
            {
                total = loaded.Data.TotalCount;
                if (total > MaxRows) return new Result<T>(new List<T>(), TooManyText(total));
            }
            else if (loaded.Data.TotalCount != total)
            {
                return Incomplete<T>();
            }

            foreach (var row in loaded.Data.Items)
            {
                var id = idOf(row);
                if (string.IsNullOrEmpty(id) || !seen.Add(id)) return Incomplete<T>();
                rows.Add(row);
            }
        }

        return rows.Count == total ? new Result<T>(rows, null) : Incomplete<T>();
    }

    private static Result<T> Incomplete<T>() => new(new List<T>(), IncompleteText);
}
