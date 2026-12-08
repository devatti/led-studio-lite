# Componenti di terze parti

Il codice di LED Studio Lite è di pubblico dominio (vedi `LICENSE`). L'installer e la cartella `publish/`
includono però anche questi componenti, ciascuno con la propria licenza:

| Componente | Uso | Licenza |
|---|---|---|
| [NAudio.Wasapi](https://github.com/naudio/NAudio) 2.2.1 | cattura audio per gli effetti musicali | MIT, Copyright 2020 Mark Heath |
| [System.Management](https://github.com/dotnet/runtime) 8.0.0 | lettura dell'hardware via WMI | MIT, Copyright (c) .NET Foundation and Contributors |
| [Runtime .NET 8](https://github.com/dotnet/runtime) (pubblicazione self-contained) | esecuzione dell'app | MIT, Copyright (c) .NET Foundation and Contributors |

Testo della licenza MIT, valido per i componenti sopra con il rispettivo titolare del copyright:

```
Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

OpenRGB non è incluso: è un programma separato (GPL-2.0) che LED Studio Lite usa tramite il suo server SDK in
rete locale. L'SDK ASUS Aura non è incluso: LED Studio Lite usa quello installato con Armoury Crate
(oggetto COM `aura.sdk.1`), se presente. Il supporto diretto alle periferiche Razer (`Core/RazerHid.cs`) è scritto da zero a partire dal
formato dei comandi documentato pubblicamente. Allo stesso modo il driver delle tastiere ASUS ROG Falchion
(`Core/AsusKeyboardHid.cs`) è scritto da zero dal formato dei comandi descritto in
[rog-falchion-macos-control](https://github.com/molson504x/rog-falchion-macos-control) (`docs/PROTOCOL.md`, MPL-2.0),
senza riusarne il codice.

Razer, Corsair, ASUS, ROG e gli altri nomi di prodotti sono marchi dei rispettivi proprietari. LED Studio Lite è
un progetto indipendente, non affiliato né approvato da questi produttori.
