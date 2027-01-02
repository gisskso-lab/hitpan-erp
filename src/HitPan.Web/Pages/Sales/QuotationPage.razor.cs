using Microsoft.JSInterop;
using System.Security.Claims;
using HitPan.Web.Components.Common;
using HitPan.Web.Components.Sales;
using HitPan.Web.Models;
using HitPan.Web.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Routing;
using MudBlazor;

namespace HitPan.Web.Pages.QuotationUi;

/// <summary>
/// 견적서 메인 페이지를 제공한다.
/// </summary>
public partial class QuotationPage : ComponentBase
{
    // 견적서 서비스다.
    [Inject] private QuotationService QuotationService { get; set; } = default!;

    // 저장 오류의 까닭을 남긴다(화면에는 한글 안내만 · DF-E-200-⑵).
    [Inject] private ILogger<QuotationPage> Logger { get; set; } = default!;

    // 인증 상태 제공자다.
    [Inject] private AuthenticationStateProvider AuthStateProvider { get; set; } = default!;

    // 20261230 결함 97 — 권한 읽기에 쓴다.
    [Inject] private HttpClient Http { get; set; } = default!;
    [Inject] private ILogger<AccountLinkApi> LinkLog { get; set; } = default!;

    // 「견적서」 칸 — 저장 = 등록(새 견적) · 수정, 삭제 = 삭제, 목록 = 조회(결함 97).
    private MenuAccessModel _quote = new();

    // 수주전환 — 새 수주서를 만드는 일이라 「수주서」 등록이다(결함 97).
    private bool _canConvertToOrder;

    // 거래처 캐시다.
    private List<PartnerListRow>? _partnerCache;

    // 품목 캐시다.
    private List<ItemListModel>? _itemCache;

    // 현재 편집 중인 견적 초안이다.
    private QuotationDraftModel? _draft;

    // 합계 정보다.
    private QuotationSummaryModel _summary = new();

    // 현재 선택 라인이다.
    private QuotationLineModel? _selectedLine;

    // 미저장 변경 여부다.
    private bool _hasUnsavedChanges;

    // 신규 문서 여부다.
    private bool _isNew = true;

    // 마지막에 고른 전표만 연다. 여는 동안과 쓰는 동안에는 다른 쓰는 일을 받지 않는다.
    private readonly HitPan.Web.Helpers.VoucherDoor _door = new();

    // 저장 · 전환의 답을 기다리는 중이다.
    private bool _isSaving;
    private int _edits;   // 저장하는 사이에 고쳤는지 센다
    private bool _isConverting;

    // 전환 완료 여부 — 전환된 문서는 수정·삭제 불가 (읽기 전용)
    private bool _isConverted => _draft?.Status == "converted";

    // 워크플로 스텝이다.
    private IReadOnlyList<DeliveryWorkflowStepModel> _workflowSteps = Array.Empty<DeliveryWorkflowStepModel>();

    [Inject] private SettingsService SettingsSvc { get; set; } = default!;

    /// <summary>
    /// 페이지 초기 데이터를 준비한다.
    /// </summary>
    protected override async Task OnInitializedAsync()
    {
        await SettingsSvc.LoadVatRoundingAsync();   // 화면의 세금 셈을 회사 설정에 맞춘다(20261230 D9 2번)
        var access = await new AccountLinkApi(Http, LinkLog).GetMenuAccessAsync(AuthStateProvider, "QUOTATION", "SALES_ORDER");
        (_quote, _canConvertToOrder) = (access[0], access[1].Actions.Create);
        if (!_quote.CanOpen) return;
        var state = await AuthStateProvider.GetAuthenticationStateAsync();
        var managerName = state.User.FindFirst("name")?.Value
                          ?? state.User.FindFirst(ClaimTypes.Name)?.Value
                          ?? "담당자";

        _draft = await QuotationService.CreateDraftAsync(managerName);
        _itemCache = await ItemsApi.GetListAsync() ?? new();
        RefreshWorkflow();
        RecalculateSummary();
    }

    /// <summary>
    /// 내부 이동 전 미저장 여부를 확인한다.
    /// </summary>
    private async Task OnBeforeInternalNavigationAsync(LocationChangingContext context)
    {
        if (!_hasUnsavedChanges)
        {
            return;
        }

        var leave = await DialogService.ShowMessageBoxAsync(
            "확인",
            "저장하지 않은 견적 내용이 있습니다. 이동하시겠습니까?",
            yesText: "이동",
            noText: "취소");

        if (leave != true)
        {
            context.PreventNavigation();
        }
    }

    /// <summary>
    /// 견적일자 변경을 반영한다.
    /// </summary>
    private async Task OnQuoteDateChangedAsync(DateTime? value)
    {
        // 날짜 칸은 전표를 열어 값이 바뀌기만 해도 이 함수를 부른다. 같은 값이면 사람이 고친 것이 아니다.
        if (_draft is null || value == _draft.QuoteDate)
        {
            return;
        }

        _draft.QuoteDate = value ?? DateTime.Today;
        MarkDirty();
        RefreshWorkflow();
        await InvokeAsync(StateHasChanged);
    }

    /// <summary>
    /// 유효기한 변경을 반영한다.
    /// </summary>
    private async Task OnValidUntilChangedAsync(DateTime? value)
    {
        // 날짜 칸은 전표를 열어 값이 바뀌기만 해도 이 함수를 부른다. 같은 값이면 사람이 고친 것이 아니다.
        if (_draft is null || value == _draft.ValidUntil)
        {
            return;
        }

        _draft.ValidUntil = value;
        MarkDirty();
        await InvokeAsync(StateHasChanged);
    }

    /// <summary>
    /// 거래처 자동완성 검색을 수행한다.
    /// </summary>
    private async Task<IEnumerable<string>> SearchPartnerAsync(string value, CancellationToken ct)
    {
        _partnerCache ??= await PartnersApi.GetListAsync() ?? new();
        if (string.IsNullOrWhiteSpace(value)) return _partnerCache.Select(p => p.PartnerName).Distinct();
        return _partnerCache.Where(p => p.PartnerName.Contains(value, StringComparison.OrdinalIgnoreCase)).Select(p => p.PartnerName).Distinct();
    }

    /// <summary>
    /// 거래처명 변경을 반영한다.
    /// </summary>
    private async Task OnPartnerNameChangedAsync(string value)
    {
        if (_draft is null)
        {
            return;
        }

        _draft.SalesCompany = value;

        // 거래처명으로 PartnerId 매핑
        _partnerCache ??= await PartnersApi.GetListAsync() ?? new();
        var matched = _partnerCache.FirstOrDefault(p => p.PartnerName == value);
        if (matched is not null)
        {
            _draft.PartnerId = matched.PartnerId;
        }

        MarkDirty();
        if (TabService.ActiveTabId is { } tabId)
        {
            TabService.UpdateSubTitle(tabId, value);
        }

        await InvokeAsync(StateHasChanged);
    }

    /// <summary>
    /// 메모 변경을 반영한다.
    /// </summary>
    private async Task OnMemoChangedAsync(string value)
    {
        if (_draft is null)
        {
            return;
        }

        _draft.Memo = value;
        MarkDirty();
        await InvokeAsync(StateHasChanged);
    }

    /// <summary>
    /// 그리드 변경 이벤트를 처리한다.
    /// </summary>
    private async Task OnGridChangedAsync()
    {
        RecalculateSummary();
        MarkDirty();
        await InvokeAsync(StateHasChanged);
    }

    /// <summary>
    /// 그리드 선택 라인을 반영한다.
    /// </summary>
    private Task OnSelectedLineChangedAsync(QuotationLineModel? line)
    {
        _selectedLine = line;
        return Task.CompletedTask;
    }

    /// <summary>
    /// 선택 변경 이벤트를 처리한다.
    /// </summary>
    private Task OnSelectionChangedAsync()
    {
        StateHasChanged();
        return Task.CompletedTask;
    }

    /// <summary>
    /// 현재 문서를 복사해서 새 문서를 만든다. 원본은 그대로 보존된다.
    /// </summary>
    private async Task CopyAsync()
    {
        using var write = _door.Write();
        if (write is null) return;
        if (_draft is null) return;

        // 기존 내용을 유지하면서 새 문서로 전환
        _draft.Id = null;
        _draft.SaveKey = Guid.NewGuid().ToString();
        _draft.DocumentNumber = null;
        _draft.Status = "draft";
        _draft.QuoteDate = DateTime.Today;
        _isNew = true;
        _hasUnsavedChanges = true;

        RefreshWorkflow();
        Snackbar.Add("문서가 복사되었습니다. 수정 후 저장해주세요.", Severity.Success);
        await InvokeAsync(StateHasChanged);
    }

    /// <summary>
    /// 새 라인을 추가한다.
    /// </summary>
    private async Task AddNewAsync()
    {
        if (_draft is null)
        {
            return;
        }

        _draft.Lines.RemoveAll(x => x.IsPlaceholder);
        var next = _draft.Lines.Count + 1;
        _draft.Lines.Add(new QuotationLineModel { No = next, SortOrder = next });
        MarkDirty();
        await InvokeAsync(StateHasChanged);
    }

    /// <summary>
    /// 견적서를 저장한다.
    /// </summary>
    private async Task SaveAsync()
    {
        using var write = _door.Write();
        if (write is null) return;
        if (_draft is null || _isSaving)
        {
            return;
        }

        if (_isConverting) return;   // 넘기는 중에 고쳐 저장하면 수주와 견적이 달라진다

        // 저장은 끝났는데 다시 읽다가 막힌 것을 「저장하지 못했다」고 알리지 않으려고 적어 둔다.
        var saved = false;
        var sent = _edits;
        _isSaving = true;   // 답이 오기 전에 다시 누르면 같은 견적이 두 장 된다
        try
        {
            if (_isNew)
            {
                // ⬛ [낡은 줄 · 20261225 고침] var createdId = await QuotationService.CreateAsync(_draft); — 막힌 까닭이 화면에 안 갔다.
                var created = await QuotationService.CreateWithMessageAsync(_draft);
                if (!created.Success || string.IsNullOrWhiteSpace(created.Id))
                {
                    Snackbar.Add(ApiErrorText.NewSaveNotice("견적서 저장 실패", created.Error), Severity.Error);
                    return;
                }

                saved = true;
                _draft.Id = created.Id;
                _isNew = false;
                var reloaded = await QuotationService.GetAsync(created.Id);
                if (reloaded is not null)
                {
                    _draft = reloaded;
                    sent = _edits;   // 화면이 저장된 값으로 돌아왔다
                }
            }
            else
            {
                if (string.IsNullOrEmpty(_draft.Id))
                {
                    Snackbar.Add("견적서 ID가 없어 갱신이 불가합니다.", Severity.Error);
                    return;
                }
                var updated = await QuotationService.UpdateWithMessageAsync(_draft.Id, _draft);
                if (!updated.Success)
                {
                    Snackbar.Add($"견적서 저장 실패: {updated.Error ?? "알 수 없는 오류"}", Severity.Error);
                    return;
                }
            }
        }
        catch (Exception ex)
        {
            // ⬛ [낡은 줄 · 20261225 고침] 예외 글(영어)을 그대로 띄웠다 → 까닭은 기록에, 화면에는 한글 안내만.
            Logger.LogWarning(ex, "견적서 저장 중 오류 (서버 저장 끝남: {Saved})", saved);
            Snackbar.Add(saved
                ? "견적서는 저장되었지만 저장한 내용을 다시 불러오지 못했습니다. 견적서 목록에서 확인해 주세요."
                : _isNew ? ApiErrorText.NewSaveUnknownText : ApiErrorText.SaveConnectionText, Severity.Error);
            return;
        }
        finally
        {
            _isSaving = false;
        }

        _hasUnsavedChanges = _edits != sent;   // 답을 기다리는 사이에 고친 것은 아직 저장 안 됐다
        if (TabService.ActiveTabId is { } tabId)
        {
            TabService.SetTabDirty(tabId, _hasUnsavedChanges);
            TabService.UpdateSubTitle(tabId, _draft.SalesCompany);
        }

        RefreshWorkflow();
        RecalculateSummary();
        Snackbar.Add("견적서 저장이 완료되었습니다.", Severity.Success);
    }

    /// <summary>
    /// 편집을 취소한다.
    /// </summary>
    private async Task CancelAsync()
    {
        if (_door.Writing) return;
        if (!_isNew && _draft is not null && !string.IsNullOrWhiteSpace(_draft.Id))
        {
            if (!await LoadQuoteAsync(_draft.Id)) return;   // 못 읽었거나 다른 견적을 골랐으면 고친 표시를 그대로 둔다
        }
        else
        {
            _door.Drop();
            var state = await AuthStateProvider.GetAuthenticationStateAsync();
            var managerName = state.User.FindFirst("name")?.Value ?? "담당자";
            _draft = await QuotationService.CreateDraftAsync(managerName);
            _isNew = true;
        }

        _hasUnsavedChanges = false;
        if (TabService.ActiveTabId is { } tabId)
        {
            TabService.SetTabDirty(tabId, false);
        }

        RecalculateSummary();
        RefreshWorkflow();
        Snackbar.Add("변경사항을 취소했습니다.", Severity.Info);
        await InvokeAsync(StateHasChanged);
    }

    /// <summary>
    /// 삭제 확인 다이얼로그를 연다.
    /// </summary>
    private async Task DeleteConfirmAsync()
    {
        using var write = _door.Write();
        if (write is null) return;
        var id = _isNew ? null : _draft?.Id;   // 창 앞에서 적어 둔 번호를 지운다
        var ok = await DialogService.ShowMessageBoxAsync(
            "삭제 확인",
            "현재 견적서를 삭제하시겠습니까?",
            yesText: "삭제",
            cancelText: "취소");
        if (ok == true)
        {
            await DeleteAsync(id);
        }
    }

    /// <summary>
    /// 견적서를 삭제하고 신규 상태로 초기화한다.
    /// </summary>
    private async Task DeleteAsync(string? id)
    {
        if (!string.IsNullOrWhiteSpace(id))
        {
            // 20261230 결함 97 — 안 지워졌는데 화면을 비우면 지워진 줄 안다. 까닭을 알리고 그대로 둔다. 저장 전 견적은 화면만 비운다.
            var deleted = await QuotationService.DeleteWithMessageAsync(id);
            if (!deleted.Success)
            {
                Snackbar.Add($"삭제하지 못했습니다. {deleted.Error}", Severity.Error);
                return;
            }
        }

        var state = await AuthStateProvider.GetAuthenticationStateAsync();
        var managerName = state.User.FindFirst("name")?.Value
                          ?? state.User.FindFirst(ClaimTypes.Name)?.Value
                          ?? "담당자";
        _draft = await QuotationService.CreateDraftAsync(managerName);
        _isNew = true;
        _selectedLine = null;
        _hasUnsavedChanges = false;
        RecalculateSummary();
        RefreshWorkflow();
        await InvokeAsync(StateHasChanged);
    }

    /// <summary>
    /// 인쇄 기능을 호출한다.
    /// </summary>
    private async Task PrintAsync()
    {
        await PrintPreview.ShowAsync("quotation", _draft?.Id, "견적서");
    }

    /// <summary>
    /// 이메일 발송 다이얼로그를 연다.
    /// </summary>
    private async Task EmailAsync()
    {
        var parameters = new DialogParameters
        {
            ["DocumentType"] = "견적서",
            ["DocumentTypeKey"] = "quotation",
            ["DocumentNo"] = _draft?.DocumentNumber ?? "신규",
            ["DocumentId"] = _draft?.Id ?? "",
            ["PartnerId"] = _draft?.PartnerId ?? ""
        };
        var options = new DialogOptions { MaxWidth = MaxWidth.Small, FullWidth = true, CloseButton = true };
        await DialogService.ShowAsync<EmailSendDialog>("이메일 발송", parameters, options);
    }

    /// <summary>
    /// 엑셀 다운로드를 호출한다.
    /// </summary>
    private async Task DownloadExcelAsync()
    {
        if (_draft is null || string.IsNullOrWhiteSpace(_draft.Id))
        {
            Snackbar.Add("저장된 견적서를 먼저 선택해주세요.", Severity.Warning);
            return;
        }

        await DocService.DownloadExcelAsync("quotation", _draft.Id);
    }

    /// <summary>
    /// PDF 다운로드를 호출한다.
    /// </summary>
    private async Task DownloadPdfAsync()
    {
        if (_draft is null || string.IsNullOrWhiteSpace(_draft.Id))
        {
            Snackbar.Add("저장된 견적서를 먼저 선택해주세요.", Severity.Warning);
            return;
        }

        // 🔴 W-G1-51 갈래 「옛 /pdf」(대표 §76 · PM 결재 §81) — [인쇄] 미리보기와 같은 전표 인쇄 문 · 같은 종.
        // 종전(#1): await DocService.DownloadPdfAsync("quotation", _draft.Id);  ← 옛 렌더러(양식 · 스타일 · 워터마크 무시)
        await PrintPreview.DownloadPdfAsync("quotation", _draft.Id, "견적서");
    }

    /// <summary>
    /// 견적서를 수주서로 전환한다.
    /// </summary>
    private async Task ConvertToSalesOrderAsync()
    {
        using var write = _door.Write();
        if (write is null) return;
        if (_draft is null || string.IsNullOrWhiteSpace(_draft.Id))
        {
            Snackbar.Add("저장된 견적서를 먼저 선택해주세요.", Severity.Warning);
            return;
        }

        if (_hasUnsavedChanges && !_isConverted)
        {
            Snackbar.Add(ApiErrorText.UnsavedBeforeConvertText, Severity.Warning);
            return;
        }

        if (_isConverting) return;   // 다시 누른 것이 「이미 전환된 견적서」로 뜨지 않게 한다
        _isConverting = true;
        try
        {
            var result = await QuotationService.ConvertToSalesOrderWithMessageAsync(_draft.Id);
            var converted = result.Id;
            if (!result.Success)
            {
                Snackbar.Add($"수주서로 전환하지 못했습니다. {result.Error}", Severity.Error);
                return;
            }

            _draft.Status = "converted";
            Snackbar.Add($"수주 전환 완료: {converted}", Severity.Success);
        }
        finally
        {
            _isConverting = false;
        }
    }

    /// <summary>
    /// 견적서 목록 팝업을 연다.
    /// </summary>
    private async Task OpenListPopupAsync()
    {
        if (_door.Writing) return;
        var options = new DialogOptions { MaxWidth = MaxWidth.ExtraLarge, FullWidth = true, CloseButton = true };
        var dialog = await DialogService.ShowAsync<QuotationList>("견적서 목록", options);
        var result = await dialog.Result;
        if (result is null || result.Canceled || result.Data is not string quoteId)
        {
            return;
        }

        await LoadQuoteAsync(quoteId);
    }

    /// <summary>견적서 한 장을 읽어 화면에 넣는다. 못 읽었거나 그 사이 다른 견적을 골랐으면 <c>false</c>.</summary>
    private async Task<bool> LoadQuoteAsync(string quoteId)
    {
        using var open = _door.Open(() => InvokeAsync(StateHasChanged));
        QuotationDraftModel? loaded = null;
        try
        {
            loaded = await QuotationService.GetAsync(quoteId);
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "견적서를 읽지 못했습니다 quoteId={QuoteId}", quoteId);
        }

        if (open.Late) return false;
        if (loaded is null)
        {
            Snackbar.Add("견적서를 불러오지 못했습니다.", Severity.Warning);
            return false;
        }

        _draft = loaded;
        _isNew = false;
        _hasUnsavedChanges = false;
        RecalculateSummary();
        RefreshWorkflow();
        await InvokeAsync(StateHasChanged);
        return true;
    }

    /// <summary>
    /// 워크플로를 다시 계산한다.
    /// </summary>
    private void RefreshWorkflow()
    {
        if (_draft is null)
        {
            return;
        }

        var bridge = new DeliveryDraftModel
        {
            DocumentType = "수주",
            DocumentNumber = _draft.DocumentNumber,
            LinkedQuoteDocumentNo = _draft.DocumentNumber
        };
        _workflowSteps = DeliveryWorkflowFactory.Build("견적", bridge);
    }

    /// <summary>
    /// 합계를 재계산한다.
    /// </summary>
    private void RecalculateSummary()
    {
        if (_draft is null)
        {
            return;
        }

        LineTaxType.Fill(_draft.Lines, _itemCache);   // 20261229 결함 49 — 면세 · 영세 줄의 세금을 0으로
        var lines = _draft.Lines.Where(x => !x.IsPlaceholder).ToList();
        _summary.SupplyAmount = lines.Sum(x => x.Amount);
        _summary.VatAmount = lines.Sum(x => x.VatAmount);
        _summary.TotalAmount = _summary.SupplyAmount + _summary.VatAmount;
    }

    /// <summary>
    /// 더티 상태를 표시한다.
    /// </summary>
    private void MarkDirty()
    {
        _edits++;
        _hasUnsavedChanges = true;
        if (TabService.ActiveTabId is { } tabId)
        {
            TabService.SetTabDirty(tabId, true);
        }
    }
}
