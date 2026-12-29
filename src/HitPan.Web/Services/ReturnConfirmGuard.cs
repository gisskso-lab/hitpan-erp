namespace HitPan.Web.Services;

/// <summary>
/// 반품 확정 앞의 한 가지 검사(20261229 결함 29). 확정은 서버에 저장된 줄로 하므로,
/// 고친 것을 저장하지 않으면 화면과 다른 수량이 확정된다. 반품을 확정하는 화면이 모두 이것을 부른다.
/// </summary>
public static class ReturnConfirmGuard
{
    /// <summary>고친 내용이 남아 있을 때의 안내.</summary>
    public const string UnsavedText = "고친 내용이 저장되지 않았습니다. 저장한 뒤 확정하세요.";

    /// <summary>확정 전 전표가 아닐 때의 안내.</summary>
    public const string NotDraftText = "확정 전인 반품만 확정할 수 있습니다.";

    /// <summary>확정을 눌러도 되는가.</summary>
    public static bool CanConfirm(string? status, bool hasUnsavedChanges) => BlockText(status, hasUnsavedChanges) is null;

    /// <summary>막는 까닭. 막지 않으면 null.</summary>
    public static string? BlockText(string? status, bool hasUnsavedChanges)
    {
        if (!string.Equals(status, "draft", StringComparison.OrdinalIgnoreCase)) return NotDraftText;
        return hasUnsavedChanges ? UnsavedText : null;
    }
}
