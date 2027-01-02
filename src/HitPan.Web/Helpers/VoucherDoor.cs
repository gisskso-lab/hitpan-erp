namespace HitPan.Web.Helpers;

/// <summary>
/// 전표 화면의 문. 마지막에 고른 전표만 화면에 넣고, 여는 동안과 저장 · 확정 · 삭제 · 전환을 하는 동안에는 다른 일을 받지 않는다.
/// </summary>
/// <remarks>
/// 답이 늦으면 화면의 전표와 처리되는 전표가 달라진다. 화면의 단추를 흐리게 하는 것만으로는 다시 그리기 전에 누른 것을 못 막아,
/// 각 함수의 첫 줄에서 <see cref="Write"/> 로 다시 막는다.
/// </remarks>
public sealed class VoucherDoor
{
    /// <summary>지금 차례. 기다리는 일이 누른 때의 차례를 적어 두고, 답이 온 뒤 달라졌으면 그 답을 버린다.</summary>
    public int Turn { get; private set; }

    /// <summary>전표를 여는 중.</summary>
    public bool Opening { get; private set; }

    /// <summary>저장 · 확정 · 삭제 · 전환이 끝나지 않았다. [목록]과 [취소]도 받지 않는다.</summary>
    public bool Writing { get; private set; }

    /// <summary>쓰는 일을 받지 않는다.</summary>
    public bool Closed => Opening || Writing;

    /// <summary>전표를 열기 시작한다. 열지 못하고 끝나도 <c>using</c> 이 풀어 준다.</summary>
    public OpenTurn Open(Action redraw)
    {
        Opening = true;
        var open = new OpenTurn(this, ++Turn, redraw);
        redraw();
        return open;
    }

    /// <summary>새 전표로 바꾼다. 열던 전표의 답이 나중에 와도 버린다.</summary>
    public void Drop()
    {
        Turn++;
        Opening = false;
    }

    /// <summary>쓰는 일을 시작한다. 받을 수 없으면 <c>null</c>.</summary>
    public IDisposable? Write()
    {
        if (Closed) return null;
        Writing = true;
        return new WriteTurn(this);
    }

    /// <summary>여는 일 하나.</summary>
    public sealed class OpenTurn(VoucherDoor door, int turn, Action redraw) : IDisposable
    {
        /// <summary>그 사이 다른 전표를 골랐다. 이 답은 버린다.</summary>
        public bool Late => turn != door.Turn;

        /// <inheritdoc />
        public void Dispose()
        {
            if (Late) return;
            door.Opening = false;
            redraw();
        }
    }

    private sealed class WriteTurn(VoucherDoor door) : IDisposable
    {
        public void Dispose() => door.Writing = false;
    }
}
