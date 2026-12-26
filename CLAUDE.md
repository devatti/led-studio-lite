# LED Studio Lite

App desktop Windows per gestire i LED RGB del PC. Rileva l'hardware, applica 75 effetti (base, animati e a tempo di
musica), salva preset e gira **in background con icona nella tray**, con
**avvio automatico all'accesso**. Interfaccia e testi in **italiano**.

Il nome visibile è «LED Studio Lite» (finestra, tray, installer, README). I nomi interni restano `LedStudio`
(exe, namespace, valore Run, mutex, `%APPDATA%\LedStudio`, AppId dell'installer): non rinominarli, altrimenti
gli aggiornamenti perdono impostazioni e avvio automatico.

Il repository è **pubblico**, con licenza **The Unlicense** (`LICENSE`, pubblico dominio). Niente dati personali
nei file (percorsi utente, seriali, email); una nuova libreria va aggiunta a `THIRD-PARTY-NOTICES.md`, che
l'installer copia nella cartella dell'app insieme a `LICENSE.txt`.

## Requisiti fondamentali (non regredire)
- **Tray + background**: chiudere la finestra la *nasconde* (`MainWindow.OnClosing`), l'app resta nella tray e
  continua ad applicare gli effetti. Si esce solo da «Esci» nel menu della tray (`App.ExitApplication`).
  `ShutdownMode="OnExplicitShutdown"`.
- **Avvio automatico**: valore `LedStudio` in `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` =
  `"<exe>" --tray`. Con `--tray` la finestra non viene mostrata. Lo scrivono sia l'app (`Core/AutoStart.cs`,
  checkbox in Impostazioni e voce nella tray) sia l'installer (task `autostart`): nome e formato devono restare uguali.
- **Istanza singola**: mutex `Local\LedStudio.SingleInstance`; una seconda istanza segnala l'evento
  `Local\LedStudio.Show` e la prima mostra la finestra.
- **README sempre aggiornato**: `README.md` è la pagina del progetto su GitHub. Dopo ogni modifica che cambia
  funzioni, effetti, installazione o comandi, aggiornarlo nello stesso commit, e aggiornare anche lo screenshot
  `docs/screenshot.png` se l'interfaccia cambia in modo visibile.

## Struttura
- `src/LedStudio/` — WPF .NET 8 (`net8.0-windows10.0.22621.0`, anche WinForms per `NotifyIcon`).
  - `App.xaml(.cs)` — avvio, istanza singola, stili del tema scuro, salvataggio impostazioni (debounce).
  - `TrayIcon.cs` — icona nella tray e menu (WinForms, alias `Forms`), colorato col tema (`ThemedColorTable`).
  - `Themes.cs` — catalogo temi (`AppTheme`) e `Themes.Apply(id)`, che sostituisce a runtime i pennelli
    (`BgBrush`, `PanelBrush`, `AccentBrush`, `AccentGradient`…) e alza `Changed`. Negli XAML e nel code-behind
    usare **sempre** `{DynamicResource}` / `SetResourceReference` per i colori, mai `StaticResource` o colori
    fissi, altrimenti il cambio tema non li aggiorna. Il tema scelto è `AppSettings.Theme`.
  - `Icons.cs` — glifi Segoe Fluent Icons per effetti e categorie hardware.
  - `MainWindow.xaml(.cs)` — pagine Illuminazione / Sfondo / Windows / Hardware rilevato / Impostazioni, anteprima LED, code-behind (niente MVVM).
    Finestra senza bordo con `WindowChrome` e barra del titolo propria (i pulsanti nella barra hanno
    `WindowChrome.IsHitTestVisibleInChrome`).
  - `Core/Models.cs` — `Rgb`, `EffectKind`, `ILightDevice`, `DetectedHardware`.
  - `Core/Effects.cs` — catalogo `Effects.All` (nome, gruppo Base/Animati/Musica/VU meter, colori usati) e
    `Effects.Render()`, puro (impostazioni + tempo + audio + `LedLayout` opzionale), usato sia dal motore sia
    dall'anteprima. `LedLayout` (in `Models.cs`) dà X/Y 0..1 per LED: le tastiere OpenRGB a matrice hanno
    posizioni reali (`OpenRgbDevice.Layout`, dalla matrix map delle zone), il resto è lineare con X crescente e
    Y = 1 − X (così «dal basso» e «da sinistra» scorrono lungo la striscia). I VU usano `AudioFrame.Vu/Left/Right`
    (dB relativi alla media degli ultimi secondi) e `Peak*` (picco con tenuta), non `Level`. Gli effetti «casuali» usano rumore
    deterministico (`Hash`/`Noise`), niente stato per LED. Nuovi effetti: aggiungerli **in fondo** a `EffectKind`
    (i nomi sono salvati in impostazioni e preset) e nel catalogo; finestra e tray si generano dal catalogo.
  - `Core/EffectEngine.cs` — loop a ~30 fps su thread di background; accende `AudioAnalyzer` solo con effetti musicali.
  - `Core/AudioAnalyzer.cs` — cattura WASAPI loopback (NAudio.Wasapi) dell'uscita predefinita, FFT 1024, 16 bande
    logaritmiche, livello e battiti con guadagno automatico; `AppClock` è l'orologio comune con gli effetti.
    Senza audio in riproduzione WASAPI non manda pacchetti: `Current` torna a zero dopo 0,25 s.
  - `Core/DeviceManager.cs` — unisce i backend, ricontrolla ogni 15 s (riconnessione OpenRGB, hot-plug).
  - `Core/OpenRgbClient.cs` + `OpenRgbBackend.cs` — protocollo SDK OpenRGB (TCP 6742, concorda la versione 3 con il pacchetto 40, ripiega sulla 0 con server vecchi:
    la 3 serve perché `UpdateMode` viene accettato solo se luminosità min/max coincidono con quelle del dispositivo);
    il backend avvia `OpenRGB.exe --server --startminimized` se trovato.
  - `Core/IdleLighting.cs` — effetto «a riposo» (`AppSettings.IdleEnabled/IdleEffect/IdleColor`): sceglie per nome
    una modalità hardware OpenRGB (Static, Breathing, Spectrum Cycle/Rainbow Wave…) e la invia con `UpdateMode`
    (+ `SaveMode` se il dispositivo ha MANUAL_SAVE). Applicato da `App.ApplyIdleDefault` all'uscita e su
    `SystemEvents.SessionEnding` (spegnimento), con il motore in pausa (`EffectEngine.Paused`).
  - `Core/RazerHid.cs` — OpenRGB manda alle Razer tutto con `RAZER_STORAGE_NO_SAVE`: al riavvio la tastiera
    riprende l'effetto salvato nel firmware (anche «spenta»). Qui l'effetto a riposo viene scritto via HID feature
    report (91 byte, CRC XOR 3..88, storage 0x01) direttamente nella memoria, con tabella modelli (nome OpenRGB →
    PID, transaction id, LED id). Il DeathAdder Elite va scritto per LED (rotella 0x01, logo 0x04): con il LED id 0
    usato da OpenRGB il salvataggio non vale; il mouse a volte risponde col pacchetto del comando precedente.
    Chiamato da `ApplyIdleAsync` (prima di OpenRGB, che allo spegnimento può non rispondere) e da
    `App.PersistIdleIfChanged` (avvio, dispositivi cambiati, impostazioni salvate). Dopo, `ResetCustomMode()`.
  - Spegnimento del PC: WPF chiude l'app appena ritorna `Application.SessionEnding`, quindi l'effetto a riposo va
    applicato in `App.OnSessionEnding` (SystemEvents.SessionEnding da solo non arriva in tempo). Se non parte, la
    tastiera resta in modalità custom e, dato che al riavvio non perde corrente, si riaccende spenta.
  - `Core/Log.cs` — `%APPDATA%\LedStudio\ledstudio.log`: avvio, fine sessione, esito dell'effetto a riposo.
  - `Core/DynamicLightingBackend.cs` — Windows 11 Illuminazione dinamica (`Windows.Devices.Lights.LampArray`).
    `LampArray.IsAvailable` non esiste nell'SDK 22621: usare `IsEnabled`.
  - `Core/AsusAuraBackend.cs` — SDK ASUS Aura (COM `aura.sdk.1`, installato con Armoury Crate / LightingService,
    non distribuito con l'app) per le periferiche ASUS che OpenRGB non supporta (ROG Falchion Ace `0B05:1A64`).
    Late binding con `dynamic`, tutte le chiamate su un thread STA dedicato; colori al massimo ogni 50 ms,
    `Color` = 0x00BBGGRR (ripiego su `Red/Green/Blue`). `SwitchMode()` toglie i LED ad Armoury Crate,
    `ReleaseControl(0)` glieli rende: all'uscita (`Dispose`) e in `OnWindowsSessionEnding`. Disattivabile con
    `AppSettings.UseAsusAura`. Non provato su hardware reale al momento della scrittura: il log riporta
    dispositivi, tipo e LED trovati.
  - `Core/AsusKeyboardHid.cs` — driver HID diretto per ROG Falchion (`0B05:193C` cavo, `193E` ricevitore) e
    Falchion Ace (`1A64`, stesso protocollo, provata e funzionante). Scritto dal formato dei comandi documentato
    pubblicamente (non da codice GPL): report di output da 65 byte (id 0 + 64) sull'interfaccia usage page 0xFF00;
    `51 2C <mode> 00 <speed> <bright 0..100> <colorMode> <dir> 02 R G B` = effetto (0x0F = Direct, prima dei
    colori per tasto), `C0 81 n 00` + n×(id R G B) con n ≤ 15 = colori, `50 55` = salva, `12 00` = firmware
    (loggato all'apertura per capire se il protocollo corrisponde). Id LED = colonna×8 + riga (15×5): nell'app il
    LED i è colonna i/5, riga i%5, con layout 2D. I colori per tasto non restano in memoria: si salva (`50 55`)
    solo l'effetto a riposo, da `PersistIdleIfChanged`, e mai in modalità Direct. Saltata se la stessa tastiera è
    già in OpenRGB o nell'SDK Aura. `Core/HidNative.cs` = enumerazione HID con capacità (usage page, lunghezze).
  - `Core/HardwareScanner.cs` — WMI (scheda madre, GPU, RAM, USB per VID di produttori RGB), solo informativo.
  - `WallpaperPage.xaml(.cs)` — pagina «Sfondo» (UserControl). Le modifiche restano nell'anteprima: il desktop si
    tocca **solo** da `ApplyAsync` («Applica», anche da `WallpaperPreviewWindow`, la prova a schermo intero) e da
    «Ripristina». Pillole e cursori si creano in `BuildOptions` da `WallpaperOptions` (record immutabile, salvato in
    `AppSettings.Wallpaper`). Le immagini ricostruite sono in cache per modello/schermo, così stili e cursori sono
    immediati; nascondendo la finestra `ReleaseMemory` libera tutto.
  - `Core/Upscaler.cs` — reti Real-ESRGAN compatte (`Assets/Models/*.onnx`, risorse incorporate) con **Windows ML**
    (`Windows.AI.MachineLearning`, incluso in Windows: niente ONNX Runtime da distribuire). GPU DirectX 12 di
    qualsiasi marca, poi ripiego sul processore, anche se il driver restituisce valori non validi. Riquadri fissi di
    304 px con 24 di bordo: `Tile` deve coincidere con `TILE` in `tools/make-models.py`. Modelli in opset 9 per
    funzionare anche su Windows 10: non usare operatori più recenti.
  - `Core/WallpaperProcessor.cs` — adattamento allo schermo, stili, regolazioni, colori principali (puro).
    `Core/PixelImage.cs` — immagine BGRA in memoria, lettura/scrittura, ridimensionamento Lanczos.
  - `Core/DesktopWallpaper.cs` — COM `IDesktopWallpaper`, uno sfondo per schermo. Le chiamate passano da
    `MonitorDpi.RealPixels`, altrimenti con scale diverse le misure degli schermi sono sbagliate. I file applicati
    stanno in `%APPDATA%\LedStudio\wallpapers` con nome sempre nuovo; `AppSettings.WallpaperBackup` è lo sfondo
    precedente e `WallpaperSource` l'originale da cui ripartire.
  - `WindowsPage.xaml(.cs)` — pagina «Windows»: tema del sistema e filtro icone, con desktop in miniatura. Windows si
    tocca **solo** con «Applica a Windows» e «Ripristina». I colori della miniatura sono quelli di Windows, quindi fissi:
    è l'eccezione alla regola di `DynamicResource`. `ColorPicker` è il selettore di colore riutilizzabile.
  - `Core/WindowsTheme.cs` — legge e scrive in HKCU gli stessi valori di Impostazioni › Colori (Personalize, DWM,
    Explorer\Accent), poi avvisa con `WM_SETTINGCHANGE "ImmersiveColorSet"`. `AccentColor` è ABGR, `ColorizationColor`
    ARGB. Il backup (`AppSettings.WindowsLookBackup`) si crea una volta sola, prima della prima modifica.
    Colori separati per componente (`TaskbarColor`, `TitleColor`): la voce 5 di `AccentPalette` è lo sfondo di barra e
    Start, `DWM\AccentColor` titoli e bordi, il resto pulsanti e dettagli. Verificato su Windows 11: la barra rilegge la
    tavolozza solo se cambiano insieme `AccentColorMenu` e la voce 3 (basta un'unità, vedi `ReloadAccent`), e Windows
    copia allora `AccentColorMenu` in `DWM\AccentColor`: i titoli vanno scritti **dopo**.
  - `Core/WindowsIcons.cs` — filtro icone: crea .ico tinti (`Core/IconImage.cs`) e cambia solo i riferimenti
    (DefaultIcon di CLSID e ProgID in HKCU, icona dei .lnk), salvando **prima** l'originale in
    `%APPDATA%\LedStudio\icons\backup.json`. Riparte sempre dalle icone originali; i nomi dei file sono sempre nuovi
    perché Windows tiene in cache le icone per percorso. L'icona delle cartelle si cambia **solo** da HKLM
    `Explorer\Shell Icons` 3 e 4 (verificato: HKCU e `Directory\DefaultIcon` non hanno effetto)
    e vale solo per elenchi e cartelle vuote: per quelle con contenuto, a icone medie o grandi, Windows disegna
    un'anteprima gialla che lo ignora. Sul desktop si usa perciò un `desktop.ini` per cartella (`SetFolderIcon`). Dopo ogni
    modifica serve `SHCNE_UPDATEITEM` **per ogni percorso** (`Refresh`): con il solo `ASSOCCHANGED` la barra delle
    applicazioni tiene le icone vecchie. La parte HKLM la fa una copia
    dell'app avviata con `--icons-admin <file>` (UAC), con icone e backup in `%ProgramData%\LedStudio\icons`.
    Tinge anche i `.url` (giochi Epic/Steam) e il menu Start (quello comune passa dalla parte amministratore).
    `--restore-icons` ripristina tutto e serve al disinstallatore, che altrimenti lascerebbe icone rotte.
    **Non riavviare Esplora risorse** per aggiornare le icone: al riavvio la barra torna a mostrare le originali per i
    programmi che hanno anche un collegamento nel menu Start, e le rilegge solo se l'icona del collegamento cambia
    davvero (`RefreshAsync` passa per un attimo dall'originale). `Core/TaskbarWatcher.cs` lo fa da solo quando la barra
    viene ricreata (messaggio `TaskbarCreated`) e all'avvio dell'app.
  - `Core/WindowIconTinter.cs` — icone dei programmi aperti: ogni secondo cerca finestre nuove sulla barra e ne
    sostituisce l'icona con `WM_SETICON`. Le icone appartengono al nostro processo: all'uscita `Stop()` **deve** rimettere
    le originali (rimandando la maniglia vecchia: con 0 la barra non si aggiorna). Avviato da `App.UpdateWindowIcons`.
  - `Core/AppSettings.cs` — JSON in `%APPDATA%\LedStudio\settings.json`; preset (`LightPreset`) con i predefiniti
    inseriti una sola volta (`PresetsSeeded`).
- `tools/make-models.py` — rigenera i modelli ONNX dai pesi ufficiali (solo Python 3, senza pacchetti).
- `tools/make-icon.ps1` — rigenera `Assets/LedStudio.ico` (multi-risoluzione) e `LedStudio.png`.
- `installer/LedStudio.iss` — Inno Setup 6, installazione per utente (`PrivilegesRequired=lowest`).
- `build.ps1` — publish self-contained win-x64 in `publish/` + installer in `dist/`.

## Comandi
```powershell
dotnet build src\LedStudio -c Debug                  # build di sviluppo
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Version 1.0.1   # publish + installer dist\LedStudio-Setup-1.0.1.exe
powershell -ExecutionPolicy Bypass -File .\build.ps1 -SkipInstaller     # solo publish
# (su questo PC l'esecuzione diretta di .\build.ps1 è bloccata dalla execution policy)
powershell -ExecutionPolicy Bypass -File tools\make-icon.ps1   # rigenera icona
```
Se `dotnet` non è nel PATH: `C:\Program Files\dotnet\dotnet.exe`. Inno Setup è in
`%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe`. Prima di ricompilare chiudere `LedStudio.exe` (resta in tray e blocca i file).

## Note sull'hardware
- I dispositivi controllabili arrivano da **OpenRGB** (scheda madre, RAM, GPU, ventole, periferiche) e da
  **Illuminazione dinamica** di Windows 11. Senza OpenRGB installato si vedono solo i dispositivi Dynamic Lighting.
- OpenRGB deve girare **come amministratore** per accedere a SMBus (RAM, RGB della scheda madre).
- Dynamic Lighting in background funziona solo se LED Studio Lite è scelto come controller in
  Impostazioni › Personalizzazione › Illuminazione dinamica.
- `UpdateLeds` di OpenRGB vuole esattamente `LedCount` colori; prima serve `SetCustomMode`.
- **Zone ridimensionabili** (uscite ARGB della scheda madre, canali di hub come il Corsair Lighting Node Core):
  OpenRGB le riporta a 0 LED finché non si indica cosa c'è collegato. LED Studio Lite le mostra comunque (pannello
  «Configura uscite», con i preset in `LedPreset.All`), salva la scelta in `AppSettings.Zones` con chiave
  `<id dispositivo>#<indice zona>` e la reimposta con `ResizeZone` (pacchetto 1000) a ogni connessione
  (`OpenRgbBackend.ApplySavedZonesAsync`).
- L'id dei dispositivi OpenRGB è `openrgb:<nome>|<seriale>` (o `|<posizione>` senza seriale): non usare il
  percorso HID, che cambia cambiando porta USB.
- La lista dispositivi nella finestra si ricostruisce solo se cambia la firma (id, LED, disponibilità), per non
  cancellare l'editor delle uscite durante il controllo periodico ogni 15 s.
- Nei controlli con fondo chiaro (ComboBox) impostare il colore del testo direttamente nel modello delle voci:
  lo stile globale implicito dei `TextBlock` (testo chiaro) prevale sulle risorse locali.

## Verifica
Non ci sono test automatici. Per verificare: compilare, avviare l'exe, controllare che chiudendo la finestra
il processo resti vivo, che una seconda istanza riapra la finestra e che `--tray` parta senza finestra.
