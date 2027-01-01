using System.Net.Http.Json;
using HitPan.Contracts.Forms;
using HitPan.Web.Models;
using HitPan.Web.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using MudBlazor;

namespace HitPan.Web.Pages.SettingsUi;

/// <summary>
/// 사용자정보설정 페이지의 상태와 이벤트를 관리한다.
/// </summary>
public partial class UserInfoPage : ComponentBase, IDisposable
{
    [Inject] private SettingsService SettingsSvc { get; set; } = default!;
    [Inject] private BillingService BillingSvc { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;
    [Inject] private IJSRuntime JSRuntime { get; set; } = default!;
    [Inject] private IHttpClientFactory HttpFactory { get; set; } = default!;
    // 작(2026-08-13) 단계4: 상시근로자수를 '제안' 하기 위해 재직자 수를 읽는다.
    [Inject] private EmployeeService EmployeeSvc { get; set; } = default!;
    // DF-E-001-⑥ (12-25) — 요금제 · 인원을 계정 화면과 같은 주소에서 읽는다(AccountSeatApi 는 DI 등록 없이 화면이 만든다).
    [Inject] private HttpClient Http { get; set; } = default!;
    [Inject] private ILogger<AccountSeatApi> SeatLog { get; set; } = default!;

    private bool _loading = true;
    private bool _saving;
    private UserInfoViewModel _model = new();

    /// <summary>재직 중인 사원 수 — 상시근로자수 입력을 돕는 참고값.</summary>
    private int? _activeEmployeeCount;

    /// <summary>
    /// 상시근로자수 칸 아래에 뜨는 안내.
    /// </summary>
    /// <remarks>
    /// 🔴 반자동 3단(사장님 2026-08-12: "자동계산하되 수동으로 수정가능하도록")의
    /// <b>제안</b> 단계다. 값을 채워 넣지 않고 <b>참고만 알려준다</b> —
    /// 법정 상시근로자수는 '연인원 ÷ 가동일수' 라 재직자 수와 다를 수 있고,
    /// 틀린 숫자로 "5인 미만 → 연차 없음" 이 판정되면 법정 미달이 되기 때문이다.
    /// </remarks>
    private string RegularEmployeeCountHint =>
        _activeEmployeeCount is null
            ? "비우면 미정입니다. 5인 미만이면 연차 규정이 달라집니다."
            : $"참고: 현재 재직자 {_activeEmployeeCount}명. 법정 상시근로자수는 이와 다를 수 있어 직접 확정하세요.";

    // 🔴 2026-08-10 (사장님 결재 · 20260810작1 T7) — 사업자등록증 기재 항목 잠금 판정.
    //   서버(SettingsService.SaveCompanyAsync)와 **같은 규칙**을 쓴다. 규칙이 갈리면
    //   화면에서는 고칠 수 있는데 저장이 조용히 무시되는 상태가 되고, 고객은 이유를 모른다.
    //
    //   규칙: 잠겨 있고(IsLockedFromLanding) + 값이 이미 있을 때만 잠근다.
    //   값이 비어 있는 칸까지 잠그면 고객이 영원히 못 채우는 칸이 된다. 지금 실제로
    //   업태·종목·주소가 비어 있는 설치본이 있다(백오피스가 그 값을 수집하지 않았다).
    //   백오피스 수집이 값을 채워 주면 그때부터 자동으로 잠긴다.
    private bool _lockBizType;
    private bool _lockBizItem;
    private bool _lockCorpNo;
    private bool _lockAddress;
    private bool _lockZipCode;

    private void RecomputeLockFlags()
    {
        var locked = _model.IsLockedFromLanding;
        _lockBizType = locked && !string.IsNullOrWhiteSpace(_model.BusinessType);
        _lockBizItem = locked && !string.IsNullOrWhiteSpace(_model.BusinessCategory);
        _lockCorpNo = locked && !string.IsNullOrWhiteSpace(_model.CorporateNo);
        _lockAddress = locked && !string.IsNullOrWhiteSpace(_model.Address);

        // 우편번호가 비어 있으면 잠그지 않는다 — [우편번호 찾기] 로 채울 수 있어야 한다.
        // ([3-V] 병렬검증 I-5/I-7: 종전엔 고정 잠금이라 빈 칸을 채울 길이 없었다)
        _lockZipCode = locked && !string.IsNullOrWhiteSpace(_model.ZipCode);
    }

    // 구독정보는 불러오지 못할 수 있다. 못 불러온 상태(null)와 "0원 요금제"를 구분해야
    // 화면이 거짓 숫자를 지어내지 않는다(사장님 지적 2026-08-09).
    private SubscriptionModel? _subscription;

    private DotNetObjectReference<UserInfoPage>? _dotNetRef;

    // 기기 등록 상태 (사장님 결재 2026-06-08 - 네이버·넷플릭스 방식)
    private bool _deviceRegistered;
    private bool _deviceDialogShown;
    // ⚠️ "등록 중..." 표시용이었으나 화면에서 그 버튼을 뺐다(2026-08-11).
    //   등록 본체(RegisterDeviceAsync)는 아래 주석대로 보존하되, 화면에 안 쓰이는 이 값은
    //   빌드 경고(헌법 #19 — 경고 0)를 남기므로 지운다. 되살릴 때 한 줄 다시 넣으면 된다.
    private bool _deviceSuccess;
    private string _deviceMessage = "";
    private int _deviceCount;
    private int _deviceLimit;

    // 🔴 시리얼 인증 제거 (사장님 지적 2026-08-09 — "설치시 진행하기에 사실상 필요 없음").
    //   시리얼 확인은 설치마법사가 맡으므로 이 화면의 입력란·검증 호출을 걷어냈다.
    //
    //   ⚠️ 기기 등록은 지우지 않고 남긴다(헌법 #1 — 확신 없으면 지우지 않는다).
    //      종전 구조는 "시리얼 인증 통과 → 그때 받은 키로 기기 등록" 이었다. 시리얼 입력이
    //      사라지면서 이 화면에서 그 키를 얻을 방법이 없어졌고, 아래 값은 항상 비어 있다.
    //      그 결과 등록 버튼은 안내만 내보내고 실제 등록까지 가지 않는다.
    //      기기 등록을 어디서 할지(설치마법사·로그인 화면 등)는 별도 결재 사항이므로,
    //      되살릴 근거가 사라지지 않도록 등록 본체는 그대로 보존한다.
    private string _lastVerifiedLicenseKey = "";

    private async Task RegisterDeviceAsync()
    {
        if (string.IsNullOrWhiteSpace(_lastVerifiedLicenseKey))
        {
            // 이 화면에는 더 이상 시리얼 입력이 없어 지금은 항상 이 갈래로 온다.
            _deviceSuccess = false;
            _deviceMessage = "이 컴퓨터 등록은 설치 과정에서 함께 진행됩니다. 등록이 필요하면 고객지원으로 문의해주세요.";
            return;
        }

        // (진행중 표시 제거 — 위 주석 참조)
        _deviceMessage = "";
        try
        {
            var http = HttpFactory.CreateClient("BackofficeApi");
            var fingerprint = await JSRuntime.InvokeAsync<string>("eval",
                "(navigator.userAgent + '|' + screen.width + 'x' + screen.height + '|' + Intl.DateTimeFormat().resolvedOptions().timeZone)");
            var userAgent = await JSRuntime.InvokeAsync<string>("eval", "navigator.userAgent");
            var osInfo = await JSRuntime.InvokeAsync<string>("eval", "navigator.platform || navigator.userAgentData?.platform || ''");

            var resp = await http.PostAsJsonAsync("api/landing/device/register", new
            {
                licenseKey = _lastVerifiedLicenseKey,
                fingerprint,
                // 🔴 2026-08-16 B-1 최종 판정 — **지금은 도달하지 않는 줄이다.**
                //   `_lastVerifiedLicenseKey` 는 :99 에서 "" 로 시작해 **어디서도 대입되지 않는다**
                //   (실측: 이 파일 4곳이 전부이고 대입은 :143 의 초기화뿐).
                //   ⇒ :103 의 조기 return 에 **항상** 걸려 이 요청 자체가 나가지 않는다.
                //   그래서 이 "pc" 는 요금을 틀리게 하지 않는다(폰이 PC 칸을 먹는 일은 없다).
                //
                //   ⚠️ 다만 **되살리는 순간 결함이 된다.** 이 화면에 시리얼 입력을 다시 넣으면
                //     휴대기기에서 등록해도 컴퓨터 칸으로 간다. 되살릴 때
                //     `hitpanDevice.getDeviceType()` 으로 바꿔야 한다(다른 경로는 전부 그렇게 한다).
                deviceType = "pc",
                deviceName = $"PC ({DateTime.Now:MMdd-HHmm})",
                userAgent,
                osInfo
            });
            var result = await resp.Content.ReadFromJsonAsync<DeviceRegisterResp>();

            if (resp.IsSuccessStatusCode && result?.Success == true && !string.IsNullOrEmpty(result.DeviceToken))
            {
                // device_token 로컬 저장 (브라우저 localStorage - 추후 DPAPI 대체)
                await JSRuntime.InvokeVoidAsync("localStorage.setItem", "hitpan_device_token", result.DeviceToken);
                await JSRuntime.InvokeVoidAsync("localStorage.setItem", "hitpan_device_id", result.DeviceId ?? "");

                _deviceRegistered = true;
                _deviceSuccess = true;
                _deviceCount = result.CurrentCount;
                _deviceLimit = result.DeviceLimit;
                _deviceMessage = "기기 등록 완료 - 인증서가 보안 저장소에 저장되었습니다.";
                _lastVerifiedLicenseKey = "";  // 메모리에서 즉시 제거
                Snackbar.Add($"기기 등록 완료 ({_deviceCount}/{_deviceLimit} 대)", Severity.Success);
            }
            else if (result?.AlreadyRegistered == true)
            {
                _deviceRegistered = true;
                _deviceMessage = "이미 등록된 기기입니다.";
            }
            else if (result?.LimitExceeded == true)
            {
                _deviceDialogShown = true;
                _deviceSuccess = false;
                _deviceCount = result.CurrentCount;
                _deviceLimit = result.DeviceLimit;
                _deviceMessage = result.Message ?? "기기 한도 초과";
                Snackbar.Add(_deviceMessage, Severity.Warning);
            }
            else
            {
                _deviceSuccess = false;
                _deviceMessage = result?.Message ?? "기기 등록 실패";
                Snackbar.Add(_deviceMessage, Severity.Error);
            }
        }
        catch (Exception ex)
        {
            _deviceMessage = $"등록 처리 중 오류: {ex.Message}";
            Snackbar.Add(_deviceMessage, Severity.Error);
        }
        finally
        {
            // (진행중 표시 제거 — 위 주석 참조)
            StateHasChanged();
        }
    }

    private class DeviceRegisterResp
    {
        public bool Success { get; set; }
        public bool AlreadyRegistered { get; set; }
        public bool LimitExceeded { get; set; }
        public string? Message { get; set; }
        public string? DeviceId { get; set; }
        public string? DeviceToken { get; set; }
        public int CurrentCount { get; set; }
        public int DeviceLimit { get; set; }
    }

    /// <summary>부가세 끝전 설정. 못 읽었으면 null 이고, 그때는 고르지 못하게 한다.</summary>
    private string? _vatRound;
    /// <summary>두 단추 가운데 켜 둘 것. 옛 값 「올림」이면 둘 다 꺼 두고 지금 셈을 글로 알린다.</summary>
    private string? VatRoundChoice => _vatRound is null ? null : VatRounding.ChoiceOf(_vatRound);
    private bool _vatRoundSaving;

    /// <summary>「반올림 / 버림」을 고르면 그 칸만 바로 저장한다. 저장하지 못하면 앞의 값으로 되돌린다.</summary>
    private async Task OnVatRoundChangedAsync(string? mode)
    {
        if (string.IsNullOrEmpty(mode) || mode == VatRoundChoice || _vatRoundSaving) return;

        var before = _vatRound;
        _vatRound = mode;
        _vatRoundSaving = true;
        StateHasChanged();
        var saved = await SettingsSvc.SaveVatRoundingAsync(mode);
        _vatRoundSaving = false;
        if (saved)
        {
            Snackbar.Add($"부가세 1원 미만을 「{(mode == "truncate" ? "버림" : "반올림")}」으로 바꿨습니다. 앞으로 저장하는 전표부터 적용됩니다.", Severity.Success);
        }
        else
        {
            _vatRound = before;
            Snackbar.Add("부가세 설정을 저장하지 못했습니다. 잠시 뒤 다시 골라 주세요.", Severity.Error);
        }
        StateHasChanged();
    }

    protected override async Task OnInitializedAsync()
    {
        try
        {
            _vatRound = await SettingsSvc.LoadVatRoundingAsync();

            // ⬛ W-S-01 갈래 A (2026-11-27 · 설계 §2-1 · PM 결재 P1 (A) + GET :205) — 사용환경 설정 루트 GET 을 서버에서 닫아
            //   불러올 때 부르지 않는다(닫힌 뒤 매번 404 · 경고 로그 · 헛호출이 남지 않게). 업태 칸은 바로 아래 회사 정보가
            //   이미 덮어쓴다(BizType) — 고객이 보는 동작은 같다. 원문 줄 보존(#1 · 다시 열 때 되살림):
            // var current = await SettingsSvc.GetAsync().ConfigureAwait(false);
            // if (current is not null)
            // {
            //     _model.BusinessType = current.IndustryType;
            // }

            // tenants 테이블에서 사업장 정보를 불러와 화면 모델에 반영한다.
            var company = await SettingsSvc.GetCompanyAsync().ConfigureAwait(false);
            if (company is not null)
            {
                _model.CompanyName = company.CompanyName;
                _model.CeoName = company.CeoName;
                _model.BusinessNo = company.BizNo;
                _model.BusinessType = company.BizType ?? string.Empty;
                _model.BusinessCategory = company.BizItem ?? string.Empty;
                _model.Phone = company.Tel ?? string.Empty;
                _model.Fax = company.Fax ?? string.Empty;
                _model.Email = company.Email ?? string.Empty;
                _model.Homepage = company.Homepage ?? string.Empty;
                _model.ZipCode = company.ZipCode ?? string.Empty;
                _model.Address = company.Address ?? string.Empty;
                _model.AddressDetail = company.AddressDetail ?? string.Empty;
                _model.CorporateNo = company.CorpNo ?? string.Empty;
                _model.BranchNo = company.SubsidiaryNo ?? string.Empty;
                _model.IsLockedFromLanding = company.IsLockedFromLanding;
                // 작(2026-08-13) 단계4 — 사업장 노무 정보를 화면에 되돌려 넣는다.
                // 🔴 이 세 줄이 없으면 저장해도 화면을 다시 열 때 늘 비어 보이고,
                //    다른 항목만 고쳐 저장하면 값이 조용히 지워진다(출력 이미지가 겪었던 그것).
                _model.TaxType = company.TaxType ?? string.Empty;
                _model.BusinessEntityType = company.BusinessEntityType ?? string.Empty;
                _model.RegularEmployeeCount = company.RegularEmployeeCount;
                _model.EmployeeCountAsOf = company.EmployeeCountAsOf;

                // 상시근로자수 '제안' 용 참고값. 실패해도 화면은 그대로 뜬다 —
                // 참고 문구가 안 보일 뿐이고, 회사정보 저장을 막을 이유가 없다.
                try
                {
                    var emps = await EmployeeSvc.GetListAsync().ConfigureAwait(false);
                    _activeEmployeeCount = emps.Count(e => e.IsActive);
                }
                catch (Exception ex)
                {
                    // 헌법 #15 — 빈 catch 금지.
                    Console.WriteLine($"[UserInfo] 재직자 수 조회 실패(참고값이라 무시): {ex.Message}");
                }

                // 저장해 둔 출력 이미지를 미리보기에 되살린다. 종전에는 이 세 줄이 없어
                // 저장 여부와 무관하게 화면을 다시 열면 그림이 늘 비어 보였다.
                _model.LogoPreviewUrl = company.LogoUrl;
                _model.SealPreviewUrl = company.SealUrl;
                _model.HeaderPreviewUrl = company.HeaderUrl;

                // 값을 다 채운 뒤에 잠금을 판정한다(값이 있어야 잠글지 알 수 있다).
                RecomputeLockFlags();
            }

            // 실제 구독 정보를 불러온다. 종전에는 "Business / 7·10" 이 코드에 적혀 있어
            // 모든 회사에 같은 거짓 정보가 보였다(사장님 지적 2026-08-09).
            // 못 불러오면 null 로 두고 화면이 "확인할 수 없습니다" 를 띄운다.
            // ⬛ [낡은 줄 · DF-E-001-⑥ (12-25)] 이 주소가 읽는 표에는 값을 넣는 곳이 없어 모든 회사에서 늘 비어 있었다.
            // ⬛ _subscription = await BillingSvc.GetSubscriptionAsync().ConfigureAwait(false);
            _subscription = await new AccountSeatApi(Http, SeatLog).GetCompanyPlanAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Snackbar.Add($"사용자정보를 불러오지 못했습니다: {ex.Message}", Severity.Error);
        }
        finally
        {
            _loading = false;
        }
    }

    // 로고·인장·헤더를 여는 별도 버튼은 제거했다(사장님 지적 2026-08-09 — "등록 안됨").
    // 그 버튼들은 파일선택창을 여는 코드가 없어 눌러도 아무 일이 없었다.
    // 이제 화면의 label 이 파일선택창을 직접 연다(.razor 의 hitpan-file-pick 참고).

    // 🔴 2026-08-10 (사장님 결재 · 20260810작1 T5) — [기본 사업장 정보 변경 요청]
    //
    //   사장님이 정하신 종단 흐름:
    //     클릭 → 사업자등록증 인증 → 바로 본사로 전송 → 본사 승인 → 시리얼 재발급 → 이메일 발송
    //
    //   ⚠️ 지금은 그 뒷단(인증·본사 접수·승인·재발급)이 아직 없다.
    //      없는 기능을 "접수되었습니다" 로 알리면 고객은 기다리는데 아무도 못 받는다.
    //      2026-08-09 에 권한 화면이 "저장되었습니다" 를 띄우고 아무 일도 안 했던 것과 같은 사고다.
    //   ⇒ 준비 중임을 사실대로 알린다. 뒷단이 붙으면 이 자리를 실제 호출로 바꾼다.
    private void OpenChangeRequest()
    {
        Snackbar.Add(
            "사업자등록증 재인증 기능을 준비하고 있습니다. 준비되면 이 화면에서 바로 요청하실 수 있습니다.",
            Severity.Info);
    }

    private async Task OpenZipcodeSearch()
    {
        _dotNetRef?.Dispose();
        _dotNetRef = DotNetObjectReference.Create(this);
        await JSRuntime.InvokeVoidAsync("openDaumPostcode", _dotNetRef).ConfigureAwait(false);
    }

    [JSInvokable]
    public async Task OnAddressSelected(string zonecode, string fullAddress)
    {
        // 잠긴 값은 주소창에서 고른 값으로도 덮지 않는다.
        // (서버가 어차피 되돌리므로, 화면만 바뀌면 "고쳤는데 저장이 안 된다" 로 보인다)
        if (!_lockZipCode)
        {
            _model.ZipCode = zonecode ?? string.Empty;
        }

        if (!_lockAddress)
        {
            _model.Address = fullAddress ?? string.Empty;
        }

        RecomputeLockFlags();
        await InvokeAsync(StateHasChanged);
    }

    // ══════════════════════════════════════════════════════════════════
    // 🔴🔴 [20261026작1 §B-4] 로고·인장·머리를 **실제로 서버에 올린다** (결-H)
    //
    // 🔴 종전에는 미리보기만 만들고 「등록되었습니다」라고 말했다. 그런데 저장할 때
    //   `KeepPathOnly` 가 `data:` 를 만나 **null 을 넣었다** — 아무것도 저장되지 않았다.
    //   주석도 그렇게 자백해 두었다: *"파일을 보관할 자리가 **마련되면** …"*.
    //   🔴 오늘 그 자리를 만들었다(결-H). 그래서 이제 **올리고 나서** 말한다.
    // 🔴 실패하면 「등록되었습니다」라고 말하지 않는다 — 사장님 지시 *"거짓문구는 모두 삭제"*.
    // ══════════════════════════════════════════════════════════════════

    private async Task OnLogoChanged(InputFileChangeEventArgs e)
    {
        var preview = await BuildPreviewAsync(e.File, allowSvg: true).ConfigureAwait(false);
        if (preview is null) return;

        var stored = await UploadCompanyImageAsync("logo", e.File).ConfigureAwait(false);
        if (stored is null) return;   // 까닭은 UploadCompanyImageAsync 가 이미 말했다.

        _model.LogoPreviewUrl = preview;
        _model.LogoStoredPath = stored;
        Snackbar.Add("로고가 등록되었습니다.", Severity.Success);
    }

    private async Task OnSealChanged(InputFileChangeEventArgs e)
    {
        var preview = await BuildPreviewAsync(e.File, allowSvg: false).ConfigureAwait(false);
        if (preview is null) return;

        var stored = await UploadCompanyImageAsync("seal", e.File).ConfigureAwait(false);
        if (stored is null) return;

        _model.SealPreviewUrl = preview;
        _model.SealStoredPath = stored;
        Snackbar.Add("인장이 등록되었습니다.", Severity.Success);
    }

    private async Task OnHeaderChanged(InputFileChangeEventArgs e)
    {
        var preview = await BuildPreviewAsync(e.File, allowSvg: false).ConfigureAwait(false);
        if (preview is null) return;

        var stored = await UploadCompanyImageAsync("header", e.File).ConfigureAwait(false);
        if (stored is null) return;

        _model.HeaderPreviewUrl = preview;
        _model.HeaderStoredPath = stored;
        Snackbar.Add("헤더 이미지가 등록되었습니다.", Severity.Success);
    }

    /// <summary>
    /// 🔴 그림을 보관소로 올리고 경로를 돌려준다 — 못 올리면 <c>null</c> 이고 까닭을 말한다.
    /// </summary>
    /// <remarks>
    /// 🔴 <b>SVG 는 보관소가 받지 않는다</b> — 작성기가 못 읽는 형식이다. 로고 칸은
    ///   화면 미리보기용으로 SVG 를 허용해 왔는데(allowSvg), 그 그림은 <b>종이에 못 나간다.</b>
    ///   그래서 거절 까닭을 서버 말 그대로 보여 준다 — 고객이 png 로 다시 올릴 수 있게.
    /// </remarks>
    private async Task<string?> UploadCompanyImageAsync(string kind, IBrowserFile? file)
    {
        if (file is null) return null;

        // 🔴 ERP API 로 가는 통로는 이 화면이 이미 쓰는 SettingsSvc 한 벌이다 —
        //   여기서 HttpClient 를 따로 만들면 주소·헤더 설정이 두 벌이 된다.
        var stream = file.OpenReadStream(CompanyImageLimits.MaxBytes);
        var (storedPath, rejection) = await SettingsSvc
            .UploadCompanyImageAsync(kind, stream, file.Name).ConfigureAwait(false);

        if (rejection is not null)
        {
            Snackbar.Add(rejection, Severity.Error);
            return null;
        }

        return storedPath;
    }

    private async Task<string?> BuildPreviewAsync(IBrowserFile? file, bool allowSvg)
    {
        if (file is null)
        {
            Snackbar.Add("파일을 선택해주세요.", Severity.Warning);
            return null;
        }
        // 🔴🔴 [2026-10-26 [3-V] P2-6 봉합] 상한과 형식 목록을 **손으로 적지 않는다.**
        //   종전에는 이 화면이 `2 * 1024 * 1024` 와 `".png" or ".jpg" or ".jpeg"` 를
        //   **세 번째 벌**로 적어 두었다 ⇒ 보관소는 `.bmp`·`.webp` 를 받는데 이 화면만
        //   거절했다. 작업지시서 §B-4 가 못박은 *"둘 다 같은 보관소를 쓴다"* 가
        //   **형식 축에서 깨져 있었다**(10/25 반려 R-1 과 같은 사고 모양).
        const long maxSize = CompanyImageLimits.MaxBytes;
        if (file.Size > maxSize)
        {
            Snackbar.Add($"파일 크기는 {CompanyImageLimits.MaxBytesLabel} 이하여야 합니다.", Severity.Warning);
            return null;
        }
        var ext = Path.GetExtension(file.Name).ToLowerInvariant();
        var allowed = CompanyImageLimits.AllowedExts.Contains(ext, StringComparer.OrdinalIgnoreCase);

        // 🔴 [[4] 경 R-9] <c>.svg</c> 는 **이 화면의 미리보기 전용 예외**다 — 보관소는 거절한다.
        //   고를 수 있게 열어 두고 말없이 거절하지 않는다. 참을 말하고 돌려보낸다.
        if (!allowed && allowSvg && ext == ".svg")
        {
            Snackbar.Add(
                "SVG 그림은 화면 미리보기만 되고 종이에는 나오지 않습니다. png · jpg · bmp · webp 로 올려 주십시오.",
                Severity.Warning);
            return null;
        }

        if (!allowed)
        {
            Snackbar.Add(
                $"그림 파일만 올릴 수 있습니다. ({string.Join(" · ", CompanyImageLimits.AllowedExts)})",
                Severity.Warning);
            return null;
        }
        await using var stream = file.OpenReadStream(maxAllowedSize: maxSize);
        using var ms = new MemoryStream();
        await stream.CopyToAsync(ms).ConfigureAwait(false);
        var base64 = Convert.ToBase64String(ms.ToArray());
        var mime = file.ContentType;
        return $"data:{mime};base64,{base64}";
    }

    // 사용자추가·관리 진입은 제거했다(사장님 지적 2026-08-09 — "기능중복으로 사실상 필요없음").
    // 직원 추가·수정은 사원관리 화면이 전담하며, 여기 있던 버튼은 안내 문구만 띄우고
    // 실제로 아무 화면도 열지 못했다.

    private async Task ApplyAsync()
    {
        _saving = true;
        // ⬛ W-S-01 갈래 A (2026-11-27 · 설계 §2-1 · PM 결재 P1 (A)) — 사용환경 설정 루트 GET/PUT 을 서버에서 닫았다.
        //   그대로 두면 [적용] 이 늘 「적용 실패」 로 끊긴다(#20 · 6단계 1단계). industry_type 을 읽는 곳은 SettingsService 뿐
        //   (소비자 0)이고 업태는 아래 회사 정보(BizType)로 저장되므로 설정 저장은 하지 않고 성공으로 갈음한다.
        //   덤: GET 실패 때 빈 모델 PUT 이 다른 칸을 기본값으로 덮어쓰던 잠재 위험도 사라진다. 원문 줄 보존(#1 · 다시 열 때 되살림):
        // var current = await SettingsSvc.GetAsync().ConfigureAwait(false) ?? new TenantSettingsModel();
        // current.IndustryType = _model.BusinessType;
        // var okSettings = await SettingsSvc.SaveAsync(current).ConfigureAwait(false);
        var okSettings = true;
        // ⬛ [합류 쪽 · 11/27 쿨타임 고침 차례 §273 V4 · 11/28 main(W-S-01 A) 합류 때 채택 안 함 — 이 화면은 이제 루트 PUT 을 안 부름]
        // var current = await SettingsSvc.GetAsync().ConfigureAwait(false) ?? new TenantSettingsModel();
        // current.IndustryType = _model.BusinessType;
        // // ⬛ [낡은 줄 · 11/27 쿨타임 고침 차례 이전] var okSettings = await SettingsSvc.SaveAsync(current).ConfigureAwait(false);
        // // 🆕 11/27 쿨타임 고침 차례(§273 V4) — 이 화면은 자동 로그아웃을 고치지 않는다 ⇒ 세 칸을 null(= 그대로 둠)로 보낸다.
        // //   GET 이 실패해 새 모델로 대신하면 켬/끔 칸 false 가 실려 자동 로그아웃이 조용히 꺼지던 길을 닫는다.
        // var okSettings = await SettingsSvc.SaveKeepCooltimeAsync(current).ConfigureAwait(false);

        // local_company 사업장 컬럼과 동일한 필드를 API로 전달한다(비고는 저장 대상 아님).
        var company = new TenantCompanyModel
        {
            // 출력 이미지 경로. 미리보기가 data: 로 시작하는 그림 데이터일 때는 보내지 않는다.
            // 저장 컬럼이 200자라 그림 데이터를 넣으면 앞 200자만 잘려 들어가 깨진 값이 남는다.
            // 파일을 보관할 자리가 생기기 전까지는 이미 저장돼 있던 경로만 지켜준다.
            // 🔴 [20261026작1 §B-4] **올라간 경로를 먼저 쓴다.** 이번에 새로 올린 것이
            //   없으면(null) 종전처럼 미리보기에서 경로만 추려 쓴다 — 예전에 주소를
            //   적어 둔 고객의 값이 지워지면 안 된다(#1).
            LogoUrl = _model.LogoStoredPath ?? KeepPathOnly(_model.LogoPreviewUrl),
            SealUrl = _model.SealStoredPath ?? KeepPathOnly(_model.SealPreviewUrl),
            HeaderUrl = _model.HeaderStoredPath ?? KeepPathOnly(_model.HeaderPreviewUrl),
            CompanyName = _model.CompanyName,
            CeoName = _model.CeoName,
            BizNo = _model.BusinessNo,
            BizType = _model.BusinessType,
            BizItem = _model.BusinessCategory,
            Tel = _model.Phone,
            Fax = _model.Fax,
            Email = _model.Email,
            Homepage = _model.Homepage,
            ZipCode = _model.ZipCode,
            Address = _model.Address,
            AddressDetail = _model.AddressDetail,
            CorpNo = _model.CorporateNo,
            SubsidiaryNo = _model.BranchNo,
            // 작(2026-08-13) 단계4 — 사업장 노무 정보.
            // 빈 문자열은 '미정' 이라 null 로 보낸다(서버도 모르는 값은 null 로 돌린다).
            TaxType = string.IsNullOrWhiteSpace(_model.TaxType) ? null : _model.TaxType,
            BusinessEntityType = string.IsNullOrWhiteSpace(_model.BusinessEntityType)
                ? null : _model.BusinessEntityType,
            RegularEmployeeCount = _model.RegularEmployeeCount,
            EmployeeCountAsOf = _model.EmployeeCountAsOf
        };
        var companyResult = await SettingsSvc.SaveCompanyDetailedAsync(company).ConfigureAwait(false);

        _saving = false;
        if (okSettings && companyResult.Saved)
        {
            // 잠긴 항목이 있으면 "적용되었습니다" 만 띄우지 않는다.
            // 무엇이 반영되지 않았는지 알려야 고객이 다음 행동을 할 수 있다(2026-08-10).
            if (companyResult.RejectedFields.Count > 0)
            {
                Snackbar.Add(
                    companyResult.Message
                        ?? $"{string.Join(" · ", companyResult.RejectedFields)} 항목은 변경되지 않았습니다.",
                    Severity.Warning);
            }
            else
            {
                Snackbar.Add("사용자정보설정이 적용되었습니다.", Severity.Success);
            }
        }
        else
        {
            Snackbar.Add("적용 실패. 다시 시도해주세요.", Severity.Error);
        }
    }

    /// <summary>
    /// 저장해도 되는 이미지 경로만 남기고, 화면에서 갓 고른 그림 데이터(data:)는 버린다.
    /// </summary>
    /// <remarks>
    /// 저장 컬럼(varchar 200자)에는 그림 자체가 들어갈 수 없다. 그림 데이터를 그대로 보내면
    /// 앞 200자만 잘려 저장돼 다음에 열 때 깨진 그림이 된다. 그럴 바에는 저장하지 않는다.
    /// 파일을 보관할 자리가 마련되면 그때 올린 파일의 경로를 넣는다.
    /// </remarks>
    private static string? KeepPathOnly(string? previewUrl)
    {
        if (string.IsNullOrWhiteSpace(previewUrl))
        {
            return null;
        }

        return previewUrl.StartsWith("data:", StringComparison.OrdinalIgnoreCase)
            ? null
            : previewUrl;
    }

    private void Close()
    {
        // ⬛ W-S-01 갈래 A (2026-11-27 · 설계 §2-7 · PM 결재 P5 「처음 화면 / 로 확정」) — 사용환경 설정을 지금 판에서 닫아
        //   [닫기] 는 처음 화면으로 간다. 원문 줄 보존(#1 · 다시 열 때 되살림):
        // Navigation.NavigateTo("/settings");
        Navigation.NavigateTo("/");
    }

    public void Dispose()
    {
        _dotNetRef?.Dispose();
    }
}

/// <summary>
/// 사용자정보설정 화면에서 편집하는 뷰 모델이다.
/// </summary>
public sealed class UserInfoViewModel
{
    public string CompanyName { get; set; } = string.Empty;
    public string ZipCode { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public string AddressDetail { get; set; } = string.Empty;
    public string BusinessNo { get; set; } = string.Empty;
    public string BranchNo { get; set; } = string.Empty;
    public string CorporateNo { get; set; } = string.Empty;
    public string BusinessType { get; set; } = string.Empty;
    public string BusinessCategory { get; set; } = string.Empty;
    public string CeoName { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string Fax { get; set; } = string.Empty;
    public string Homepage { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Note { get; set; } = string.Empty;
    public string? LogoPreviewUrl { get; set; }
    public string? SealPreviewUrl { get; set; }
    public string? HeaderPreviewUrl { get; set; }

    // ───────────────────────────────────────────────────────────────
    // 🔴 [20261026작1 §B-4] 보관소에 **실제로 올라간** 그림의 경로 (DB-148 · 결-H)
    //
    // 🔴 미리보기(`*PreviewUrl`)와 **다른 칸이다.** 미리보기는 브라우저가 화면에
    //   띄우는 `data:` 글자이고, 이쪽은 서버가 보관한 파일의 경로다.
    //   종전에는 미리보기 하나로 두 일을 하려 해서 `KeepPathOnly` 가
    //   `data:` 를 만나면 **null 을 저장**했다 — 그런데 화면은
    //   「로고가 등록되었습니다」라고 말했다. **고객 화면에 거짓이 있었다.**
    // ───────────────────────────────────────────────────────────────

    /// <summary>보관소에 올라간 로고 경로. <c>null</c> 이면 이번에 새로 올린 것이 없다.</summary>
    public string? LogoStoredPath { get; set; }

    /// <summary>보관소에 올라간 인장 경로.</summary>
    public string? SealStoredPath { get; set; }

    /// <summary>보관소에 올라간 출력 머리 경로.</summary>
    public string? HeaderStoredPath { get; set; }

    // 헌법 #35 (사장님 결재 2026-06-04) — 랜딩 가입 자동 반영 잠금 플래그
    // 1이면 회사명·사업자번호·대표자명 핵심 3필드 변경 불가
    public bool IsLockedFromLanding { get; set; }

    // ───────────────────────────────────────────────────────────────
    // 사업장 노무 정보 — 작(2026-08-13) 그룹웨어 단계4 토대
    //
    // 🔴 사장님(2026-08-12): "사업장의 직원수, 규모, 법인,개인,면세사업장, 등
    //    여러상황이 있어서 자동화는 현실적으로 어려워. 반자동원칙"
    // ───────────────────────────────────────────────────────────────

    /// <summary>과세 유형: taxable 과세 / tax_free 면세. 빈 값 = 미정.</summary>
    /// <remarks>
    /// 🔴 컬럼은 처음부터 있었는데 조회·저장·화면 어디에도 없어 <b>값을 넣을 방법이 없었다</b>.
    /// </remarks>
    public string TaxType { get; set; } = string.Empty;

    /// <summary>법인/개인: corporate 법인 / individual 개인. 빈 값 = 미정.</summary>
    public string BusinessEntityType { get; set; } = string.Empty;

    /// <summary>
    /// 상시근로자수. <c>null</c> = 미정.
    /// </summary>
    /// <remarks>
    /// 🔴 자동으로 채우지 않는다. 법정 계산이 '연인원 ÷ 가동일수' 라 사원 행을 세면 틀리고,
    /// 그 숫자로 "5인 미만 → 연차 없음" 이 판정되면 법정 미달이 된다.
    /// 화면이 <b>현재 재직자 수를 제안</b>하고 사람이 확정한다(반자동 3단).
    /// </remarks>
    public int? RegularEmployeeCount { get; set; }

    /// <summary>상시근로자수 기준일 — 이 숫자가 언제 기준인지.</summary>
    public DateTime? EmployeeCountAsOf { get; set; }
}

// 구독정보 표시용 모델(SubscriptionInfoViewModel)은 제거했다.
// 이 화면 전용으로 따로 두다 보니 실제 구독 API 와 이어지지 않은 채 코드에 적힌 값만 보여줬다.
// 이제 구독결제 화면과 같은 SubscriptionModel(HitPan.Web.Models)을 함께 쓴다.
