# Componenti di terze parti

Il codice di LED Studio Lite è di pubblico dominio (vedi `LICENSE`). L'installer e la cartella `publish/`
includono però anche questi componenti, ciascuno con la propria licenza:

| Componente | Uso | Licenza |
|---|---|---|
| [NAudio.Wasapi](https://github.com/naudio/NAudio) 2.2.1 | cattura audio per gli effetti musicali | MIT, Copyright 2020 Mark Heath |
| [System.Management](https://github.com/dotnet/runtime) 8.0.0 | lettura dell'hardware via WMI | MIT, Copyright (c) .NET Foundation and Contributors |
| [Runtime .NET 8](https://github.com/dotnet/runtime) (pubblicazione self-contained) | esecuzione dell'app | MIT, Copyright (c) .NET Foundation and Contributors |
| [Real-ESRGAN](https://github.com/xinntao/Real-ESRGAN) v0.2.5.0, modelli `realesr-general-x4v3`, `realesr-general-wdn-x4v3` e `realesr-animevideov3` | miglioramento degli sfondi; convertiti in ONNX a 16 bit da `tools/make-models.py` (`photo.onnx` è la media dei due modelli general) | BSD-3-Clause, Copyright (c) 2021, Xintao Wang |

Testo della licenza MIT, valido per i componenti MIT sopra con il rispettivo titolare del copyright:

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

Testo della licenza BSD-3-Clause di Real-ESRGAN:

```
BSD 3-Clause License

Copyright (c) 2021, Xintao Wang
All rights reserved.

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are met:

1. Redistributions of source code must retain the above copyright notice, this
   list of conditions and the following disclaimer.

2. Redistributions in binary form must reproduce the above copyright notice,
   this list of conditions and the following disclaimer in the documentation
   and/or other materials provided with the distribution.

3. Neither the name of the copyright holder nor the names of its
   contributors may be used to endorse or promote products derived from
   this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS"
AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE
IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE
FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL
DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR
SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER
CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY,
OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
```

I modelli sono eseguiti da Windows ML, parte di Windows e non distribuito con l'app.

OpenRGB non è incluso: è un programma separato (GPL-2.0) che LED Studio Lite usa tramite il suo server SDK in
rete locale. L'SDK ASUS Aura non è incluso: LED Studio Lite usa quello installato con Armoury Crate
(oggetto COM `aura.sdk.1`), se presente. Il supporto diretto alle periferiche Razer (`Core/RazerHid.cs`) è scritto da zero a partire dal
formato dei comandi documentato pubblicamente. Allo stesso modo il driver delle tastiere ASUS ROG Falchion
(`Core/AsusKeyboardHid.cs`) è scritto da zero dal formato dei comandi descritto in
[rog-falchion-macos-control](https://github.com/molson504x/rog-falchion-macos-control) (`docs/PROTOCOL.md`, MPL-2.0),
senza riusarne il codice.

Razer, Corsair, ASUS, ROG e gli altri nomi di prodotti sono marchi dei rispettivi proprietari. LED Studio Lite è
un progetto indipendente, non affiliato né approvato da questi produttori.
