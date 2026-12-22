using Nitpick.Imaging;

namespace Nitpick.Prototype;

/// <summary>
/// A borderless topmost window at an exact physical position that never takes focus. A strip at the bottom
/// keeps changing, because Desktop Duplication only returns frames when something is presented.
/// </summary>
internal abstract class FixtureForm : Form
{
    internal const int HeartbeatHeight = 8;

    private const int WmDpiChanged = 0x02E0;
    private const int WsExNoActivate = 0x08000000;
    private const int WsExTopmost = 0x00000008;
    private const int WsExToolWindow = 0x00000080;

    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 30 };
    private readonly PixelRect _bounds;

    protected FixtureForm(PixelRect bounds)
    {
        _bounds = bounds;
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        DoubleBuffered = true;
        SetBounds(bounds.X, bounds.Y, bounds.Width, bounds.Height);
        _timer.Tick += (_, _) =>
        {
            TickCount++;
            Tick();
        };
    }

    protected int TickCount { get; private set; }

    protected Rectangle HeartbeatArea => new(0, _bounds.Height - HeartbeatHeight, _bounds.Width, HeartbeatHeight);

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams parameters = base.CreateParams;
            parameters.ExStyle |= WsExNoActivate | WsExTopmost | WsExToolWindow;
            return parameters;
        }
    }

    /// <summary>Shows a fixture on its own UI thread, runs <paramref name="action"/>, then closes it.</summary>
    internal static void RunWith(Func<FixtureForm> create, Action action)
    {
        using var ready = new ManualResetEventSlim();
        FixtureForm? form = null;
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                form = create();
                form.Shown += (_, _) => ready.Set();
                Application.Run(form);
            }
            catch (Exception exception)
            {
                failure = exception;
                ready.Set();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        ready.Wait();
        if (failure is not null)
            throw new InvalidOperationException("The test window failed.", failure);

        try
        {
            // Let the window's open animation finish so pixels are final.
            Thread.Sleep(700);
            action();
        }
        finally
        {
            form!.BeginInvoke(form.Close);
            thread.Join();
        }

        if (failure is not null)
            throw new InvalidOperationException("The test window failed.", failure);
    }

    /// <summary>Called about 30 times per second to change the heartbeat strip.</summary>
    protected abstract void Tick();

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        SetBounds(_bounds.X, _bounds.Y, _bounds.Width, _bounds.Height);
        _timer.Start();
    }

    /// <summary>Ignores DPI changes so a window spanning two monitors keeps its physical size.</summary>
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmDpiChanged)
            return;
        base.WndProc(ref m);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _timer.Dispose();
        base.Dispose(disposing);
    }
}
