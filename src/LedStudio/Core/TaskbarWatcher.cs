using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Interop;

namespace LedStudio.Core;

/// <summary>
/// Quando Esplora risorse riparte (accesso a Windows, blocco, aggiornamento) la barra mostra di nuovo alcune icone
/// originali anche se i collegamenti sono tinti. Windows annuncia la barra nuova con il messaggio «TaskbarCreated»:
/// da lì si fanno ripassare le icone, più volte perché su certi PC la barra impiega oltre dieci secondi a riempirsi.
/// Va creato sul thread dell'interfaccia.
/// </summary>
public sealed class TaskbarWatcher : IDisposable
{
    private static readonly int[] DelaysSeconds = { 4, 12, 25 };

    private readonly HwndSource _window;
    private readonly uint _created = RegisterWindowMessage("TaskbarCreated");
    private readonly Func<bool> _active;
    private CancellationTokenSource _pending = new();

    /// <param name="active">Dice se il filtro delle icone è in uso.</param>
    public TaskbarWatcher(Func<bool> active)
    {
        _active = active;
        // finestra invisibile ma «vera»: quelle solo per messaggi non ricevono gli annunci generali
        _window = new HwndSource(new HwndSourceParameters("LedStudio.Taskbar", 0, 0) { WindowStyle = unchecked((int)0x80000000), ExtendedWindowStyle = 0x80 });
        _window.AddHook(OnMessage);
    }

    private nint OnMessage(nint window, int message, nint w, nint l, ref bool handled)
    {
        if ((uint)message == _created) Schedule();
        return 0;
    }

    /// <summary>Fa ripassare le icone nei prossimi secondi; una nuova chiamata sostituisce quelle in attesa.</summary>
    public async void Schedule()
    {
        _pending.Cancel();
        var cancel = (_pending = new CancellationTokenSource()).Token;
        try
        {
            int elapsed = 0;
            foreach (int at in DelaysSeconds)
            {
                await Task.Delay((at - elapsed) * 1000, cancel);
                elapsed = at;
                if (!_active()) return;
                await WindowsIcons.RefreshAsync();
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Log.Write("Icone: aggiornamento della barra non riuscito: " + ex.Message); }
    }

    public void Dispose()
    {
        _pending.Cancel();
        _window.Dispose();
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessage(string name);
}
