# LED Studio Lite

App per Windows che gestisce i LED RGB del PC (scheda madre, RAM, scheda video, ventole, tastiera, mouse)
da un'unica finestra. Gira in background con un'icona nell'area di notifica, parte da sola all'accesso
e può far seguire alle luci il ritmo della musica.

![LED Studio Lite](docs/screenshot.png)

## Funzioni

- **Rilevamento dei dispositivi** tramite [OpenRGB](https://openrgb.org) (centinaia di dispositivi: ASUS Aura,
  MSI Mystic Light, Gigabyte RGB Fusion, ASRock Polychrome, Corsair, Razer, Logitech, SteelSeries…) e
  tramite l'**Illuminazione dinamica** di Windows 11. Le periferiche ASUS Aura Sync che OpenRGB non supporta
  (es. ROG Falchion Ace) passano dall'**SDK ASUS Aura** installato con Armoury Crate. Le tastiere **ROG Falchion**
  e **Falchion Ace** sono comandate anche direttamente via USB, senza nessun altro software.
- **Hardware rilevato**: elenco di scheda madre, GPU, RAM e periferiche USB di produttori RGB, anche quelle
  non ancora controllabili.
- **75 effetti** con anteprima dal vivo, colori, velocità e luminosità regolabili:
  - *Base*: Statico, Sfumatura, Respiro, Ciclo colori, Arcobaleno, Spento
  - *Animati*: Onda, Respiro arcobaleno, Scanner, Meteora, Stelle, Fuoco, Aurora, Alternato, Stroboscopio,
    Sirena polizia, Scintillio, Coriandoli, Inseguimento, Doppia cometa, Palline, Onde concentriche, Plasma,
    Lava, Pioggia digitale, Temporale, Candela, Battito cardiaco, Blocchi, Respiro doppio, Riempimento,
    Oceano, Tramonto, Fuochi d'artificio, Neve, Pioggia, Lucciole, Galassia, Ghiaccio, Caleidoscopio,
    Spirale, Tunnel, Radar, Insegna al neon, Glitch, Mosaico, Pastelli, Natale, Tricolore
  - *Musica* ♪: Pulsazione, Colore a tempo, Spettro, Spettro a specchio, Bassi · medi · alti, Arcobaleno a
    ritmo, Flash sul battito, Onda sul battito, Fuoco a ritmo, Coriandoli a ritmo, Stroboscopio a ritmo,
    Bassi dal centro, Tonalità, Scintille sugli alti, Inseguimento a ritmo, Plasma a ritmo
  - *VU meter* ♪: VU meter, VU orizzontale, VU verticale, VU centrale, VU stereo (sinistro/destro),
    VU a colori, Equalizzatore, Equalizzatore a specchio, VU arcobaleno, VU circolare — con indicatore di picco
- **Effetti a tempo di musica**: analizzano l'audio in riproduzione sul PC (musica, giochi, video) senza
  microfono, con rilevamento del battito e spettro a 16 bande. Il guadagno è automatico, quindi funzionano a
  qualsiasi volume; il cursore «Sensibilità» li rende più o meno reattivi. I VU meter misurano il volume in
  decibel rispetto alla media degli ultimi secondi, così si muovono anche con la musica molto compressa.
- **Effetti che conoscono la forma della tastiera**: sulle tastiere a matrice (es. Razer) VU orizzontale e
  verticale, equalizzatori, onde, plasma, spirale, tunnel, radar, fuochi d'artificio e neve usano la
  posizione reale dei tasti; su strisce e ventole
  scorrono lungo i LED.
- **Preset**: salva effetto, colori, velocità e luminosità con un nome e richiamali con un clic, dalla finestra
  o dal menu dell'icona. Ci sono già alcuni preset pronti (Oceano, Tramonto, Fuoco, Aurora, Party…),
  modificabili ed eliminabili.
- **Uscite configurabili**: per hub di ventole (es. Corsair Lighting Node Core) e uscite ARGB della scheda
  madre indichi cosa è collegato (preset per le ventole Corsair LL, QL, SP RGB Elite, HD, ML o numero di
  LED). La configurazione viene ripristinata a ogni avvio.
- **Sfondo del desktop**: sistema le immagini a bassa risoluzione che, messe come sfondo, sgranano.
  - *Ricostruzione dei dettagli con l'IA*, tutta sul PC: tre piccole reti generative open source (Real-ESRGAN,
    6 MB in tutto) per foto, foto rovinate dalla compressione e disegni/anime. Usa qualsiasi scheda video DirectX 12
    (NVIDIA GTX e RTX, AMD, Intel, anche integrate) e, se manca, il processore. Non servono CUDA né altri programmi.
  - *Stili*: Vivido, Cinema, Neon, Notte, Vintage, Pastello, Noir e Colori LED (due tonalità, i colori dei LED).
  - *Regolazioni*: luminosità, contrasto, saturazione, calore, nitidezza, sfocatura, bagliore, vignettatura, grana.
  - *Adattamento* a ogni schermo: ritaglio con posizione a scelta, o immagine intera con i bordi sfocati.
  - *Anteprima e conferma*: confronto prima/dopo, zoom ai pixel reali e prova a schermo intero. Il desktop cambia
    solo premendo «Applica», e si può ripristinare lo sfondo precedente o salvare l'immagine in un file.
  - *LED abbinati*: con «Applica» i LED possono prendere i due colori principali dello sfondo.
- **Tema di Windows**: i colori veri del sistema, da una sola pagina con un desktop in miniatura come anteprima.
  - *Modalità* scura, chiara o mista; *effetti* di trasparenza e animazione; dieci combinazioni pronte.
  - *Colori*, uno per tutto o diversi per ogni componente: barra delle applicazioni e Start, barre del titolo e bordi,
    pulsanti e dettagli, icone (per esempio icone viola e barra blu). Si possono prendere dallo sfondo o dai LED. Il
    colore sulla barra è permesso da Windows solo in modalità scura o mista.
  - *Filtro icone*: porta su una tonalità a scelta cartelle e collegamenti del desktop (anche i giochi Epic e Steam),
    menu Start, barra delle applicazioni, Questo PC, Cestino e, volendo, i documenti. I **programmi aperti** vengono
    ricolorati al volo, anche se non sono fissati, finché LED Studio Lite è attivo. I programmi non vengono modificati.
    Le cartelle del desktop ricevono un piccolo `desktop.ini` nascosto. Le altre cartelle e i collegamenti comuni a tutti
    gli utenti richiedono l'autorizzazione di amministratore. Limiti di Windows: restano come sono le app dello Store, i
    programmi avviati come amministratore e, con icone medie o grandi, le cartelle con file fuori dal desktop.
  - Windows cambia solo premendo «Applica a Windows»; «Ripristina» rimette colori, effetti e icone com'erano. Le
    icone tornano originali anche disinstallando l'app.
- **Interfaccia da setup gaming**: tema scuro con accenti al neon, anteprima LED con riflesso, barra luminosa
  in alto che segue i colori dei LED in tempo reale e icone per dispositivi ed effetti.
- **8 temi** selezionabili in *Impostazioni › Tema*, applicati all'istante anche al menu dell'icona:
  Neon, Inferno, Toxic, Synthwave, Glacier, Oro, Stealth, RGB.
- **Sempre attivo**: chiudendo la finestra l'app resta nell'area di notifica. Dal menu dell'icona: preset,
  effetti, accendi/spegni, avvio con Windows, esci.
- **Avvio automatico** all'accesso a Windows, direttamente in background.
- **LED accesi anche ad app chiusa**: in *Impostazioni › Quando LED Studio Lite non è attivo* scegli colore fisso,
  respiro, arcobaleno o spenti. Quando esci da LED Studio Lite o spegni il PC l'effetto viene passato ai
  dispositivi, che lo eseguono da soli. Quelli che lo salvano in memoria (es. Corsair Lighting Node) lo
  mostrano anche all'accensione, prima dell'accesso a Windows. Per le periferiche Razer supportate
  (tastiera Cynosa Chroma, mouse DeathAdder Elite), che OpenRGB non sa salvare, LED Studio Lite scrive l'effetto
  direttamente nella loro memoria, all'avvio e a ogni modifica, così resta anche dopo uno spegnimento
  brusco. Gli eventi di uscita e spegnimento sono registrati in `%APPDATA%\LedStudio\ledstudio.log`; la scheda indica dispositivo per dispositivo
  cosa succede, e «Prova per 5 secondi» mostra il risultato.

![Pagina Sfondo](docs/screenshot-sfondo.png)

![Pagina Windows](docs/screenshot-windows.png)

## Installazione

1. Scarica ed esegui `LedStudio-Setup-<versione>.exe` dalla pagina *Releases* (non serve installare .NET),
   oppure compilalo dal codice come spiegato più sotto.
2. Per controllare scheda madre, RAM, GPU e ventole installa anche [OpenRGB](https://openrgb.org):
   LED Studio Lite lo trova e lo avvia da solo. Per RAM e RGB della scheda madre OpenRGB deve girare
   **come amministratore**.
3. Per le periferiche compatibili con l'Illuminazione dinamica di Windows 11 non serve altro. Perché
   LED Studio Lite le controlli anche in background, sceglilo come app di controllo in
   *Impostazioni › Personalizzazione › Illuminazione dinamica*.
4. Le tastiere ASUS ROG Falchion e Falchion Ace funzionano senza altri programmi; chiudi Armoury Crate, che altrimenti
   si contende i LED. Per le altre periferiche ASUS che OpenRGB non riconosce lascia installato **Armoury Crate**:
   LED Studio Lite usa il suo SDK Aura e, mentre è attivo, prende il controllo dei LED; all'uscita torna
   l'effetto di Armoury Crate. Si può disattivare in *Impostazioni › ASUS Aura*.

Se un altro software RGB (iCUE, Synapse, Armoury Crate…) è attivo, può contendersi il controllo dei LED.

## Compilare dal codice

Requisiti: Windows 10/11, [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) e, per l'installer,
[Inno Setup 6](https://jrsoftware.org/isinfo.php).

```powershell
dotnet build src\LedStudio -c Debug        # build di sviluppo
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Version 1.0.1   # publish self-contained + installer in dist\
```

## Struttura del progetto

| Percorso | Contenuto |
|---|---|
| `src/LedStudio/` | App WPF .NET 8: finestra, icona nella tray, avvio |
| `src/LedStudio/Core/` | Backend OpenRGB, Illuminazione dinamica e ASUS Aura, effetti, analisi audio, impostazioni |
| `installer/` | Script Inno Setup |
| `src/LedStudio/Assets/Models/` | Reti per migliorare gli sfondi (ONNX) |
| `tools/make-icon.ps1` | Genera l'icona dell'app |
| `tools/make-models.py` | Converte i pesi ufficiali di Real-ESRGAN nei modelli dell'app |
| `build.ps1` | Compila e crea l'installer |

Le impostazioni (effetto, preset, uscite configurate, tema) sono in `%APPDATA%\LedStudio\settings.json`, gli
sfondi applicati in `%APPDATA%\LedStudio\wallpapers`.

## Licenza

Pubblico dominio, con [The Unlicense](LICENSE): puoi copiare, modificare, distribuire e vendere il codice,
per qualsiasi scopo, senza chiedere permesso e senza obbligo di citare l'autore. Il software è fornito così
com'è, senza garanzie.

L'installer include alcune librerie con licenza MIT (NAudio, System.Management, runtime .NET) e i modelli
Real-ESRGAN con licenza BSD-3-Clause: vedi
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). Razer, Corsair, ASUS e gli altri nomi citati sono marchi dei
rispettivi proprietari; LED Studio Lite è un progetto indipendente e non è affiliato a nessuno di loro.
