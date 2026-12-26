"""Rigenera i modelli di src/LedStudio/Assets/Models dai pesi ufficiali di Real-ESRGAN (BSD-3-Clause).

    py tools/make-models.py <cartella con i .pth>

I pesi si scaricano da https://github.com/xinntao/Real-ESRGAN/releases/tag/v0.2.5.0 (vengono controllati gli
SHA-256). Serve solo Python 3: niente PyTorch né pacchetto onnx, il file ONNX viene scritto direttamente.

Scelte per Windows ML (la versione inclusa in Windows, che capisce opset fino a 9 già da Windows 10 1903):
- opset 9; PixelShuffle diventa DepthToSpace (ordine DCR) riordinando i canali dell'ultima convoluzione;
- l'immagine di partenza ingrandita 4x si somma prima di DepthToSpace, concatenando l'ingresso 16 volte;
- pesi a 16 bit riportati a 32 con Cast: file dimezzati, calcoli in float normale;
- ingresso fisso 1x3xTILExTILE, RGB 0..1 (TILE deve coincidere con Upscaler.Tile).
"""
import hashlib
import io
import pathlib
import pickle
import struct
import sys
import zipfile

TILE = 304
SHA256 = {
    "realesr-general-x4v3.pth": "8dc7edb9ac80ccdc30c3a5dca6616509367f05fbc184ad95b731f05bece96292",
    "realesr-general-wdn-x4v3.pth": "1641f8c4464b9f097c9fdda5589273713f67cf59f3d909e0bd688f0cee269dca",
    "realesr-animevideov3.pth": "b8a8376811077954d82ca3fcf476f1ac3da3e8a68a4f4d71363008000a18b75d",
}


# ---------- lettura dei .pth ----------

class StateDict(dict):
    """Come OrderedDict: PyTorch le assegna anche l'attributo _metadata."""


class Reader(pickle.Unpickler):
    """Accetta solo ciò che serve a un dizionario di tensori float32: nessun codice arbitrario."""

    def __init__(self, archive, root):
        super().__init__(io.BytesIO(archive.read(f"{root}/data.pkl")))
        self.archive, self.root = archive, root

    def persistent_load(self, pid):
        _, kind, key, _, _ = pid
        if kind != "float":
            raise pickle.UnpicklingError(f"tipo {kind} non previsto")
        raw = self.archive.read(f"{self.root}/data/{key}")
        return struct.unpack(f"<{len(raw) // 4}f", raw)

    def find_class(self, module, name):
        if (module, name) == ("collections", "OrderedDict"):
            return StateDict
        if (module, name) == ("torch", "FloatStorage"):
            return "float"
        if (module, name) == ("torch._utils", "_rebuild_tensor_v2"):
            return rebuild
        raise pickle.UnpicklingError(f"{module}.{name} non consentito")


def rebuild(storage, offset, size, stride, *_):
    expected, n = [], 1
    for d in reversed(size):
        expected.insert(0, n)
        n *= d
    if tuple(stride) != tuple(expected):
        raise pickle.UnpicklingError("tensore non contiguo")
    return tuple(size), storage[offset:offset + n]


def load(folder, name):
    path = folder / name
    if hashlib.sha256(path.read_bytes()).hexdigest() != SHA256[name]:
        sys.exit(f"{name}: SHA-256 diverso da quello atteso")
    with zipfile.ZipFile(path) as z:
        root = next(n for n in z.namelist() if n.endswith("/data.pkl")).rsplit("/", 1)[0]
        data = Reader(z, root).load()
    return data.get("params_ema") or data["params"]


def blend(a, b, t):
    return {k: (a[k][0], [x * (1 - t) + y * t for x, y in zip(a[k][1], b[k][1])]) for k in a}


# ---------- scrittura ONNX (protobuf) ----------

def varint(n):
    out = b""
    while n > 127:
        out += bytes([n & 127 | 128])
        n >>= 7
    return out + bytes([n])


def num(field, n):
    return varint(field << 3) + varint(n)


def blob(field, data):
    data = data.encode() if isinstance(data, str) else data
    return varint(field << 3 | 2) + varint(len(data)) + data


def attr(name, value):
    if isinstance(value, int):
        return blob(5, blob(1, name) + num(3, value) + num(20, 2))
    return blob(5, blob(1, name) + b"".join(num(8, v) for v in value) + num(20, 7))


def node(op, inputs, output, **attrs):
    return blob(1, b"".join(blob(1, i) for i in inputs) + blob(2, output) + blob(4, op)
                + b"".join(attr(k, v) for k, v in attrs.items()))


def tensor_info(field, name, dims):
    shape = b"".join(blob(1, num(1, d)) for d in dims)
    return blob(field, blob(1, name) + blob(2, blob(1, num(1, 1) + blob(2, shape))))


def export(params, path):
    nodes, casts, inits = b"", b"", b""

    def weight(name, dims, values):
        nonlocal casts, inits
        inits += blob(5, b"".join(num(1, d) for d in dims) + num(2, 10) + blob(8, name + "_h")
                      + blob(9, struct.pack(f"<{len(values)}e", *values)))
        casts += node("Cast", [name + "_h"], name, to=1)
        return name

    last = max(int(k.split(".")[1]) for k in params)
    x = "input"
    for i in range(last + 1):
        dims, w = params[f"body.{i}.weight"]
        if len(dims) == 1:
            nodes += node("PRelu", [x, weight(f"w{i}", (dims[0], 1, 1), w)], f"x{i}")
        else:
            bias = params[f"body.{i}.bias"][1]
            if i == last:  # ordine PyTorch c*16+b -> ordine DCR b*3+c
                order = [c * 16 + b for b in range(16) for c in range(3)]
                step = len(w) // dims[0]
                w = [v for o in order for v in w[o * step:(o + 1) * step]]
                bias = [bias[o] for o in order]
            nodes += node("Conv", [x, weight(f"w{i}", dims, w), weight(f"b{i}", (dims[0],), bias)], f"x{i}",
                          kernel_shape=[3, 3], pads=[1, 1, 1, 1])
        x = f"x{i}"
    nodes += node("Concat", ["input"] * 16, "base", axis=1)
    nodes += node("Add", [x, "base"], "sum")
    nodes += node("DepthToSpace", ["sum"], "output", blocksize=4)

    graph = (casts + nodes + blob(2, "SRVGGNetCompact") + inits
             + tensor_info(11, "input", (1, 3, TILE, TILE))
             + tensor_info(12, "output", (1, 3, TILE * 4, TILE * 4)))
    path.write_bytes(num(1, 4) + blob(2, "LedStudio make-models.py") + blob(7, graph)
                     + blob(8, blob(1, "") + num(2, 9)))
    print(f"{path.name}: {path.stat().st_size / 1e6:.1f} MB")


if __name__ == "__main__":
    if len(sys.argv) != 2:
        sys.exit(__doc__)
    src = pathlib.Path(sys.argv[1])
    dst = pathlib.Path(__file__).resolve().parent.parent / "src/LedStudio/Assets/Models"
    dst.mkdir(parents=True, exist_ok=True)
    clean = load(src, "realesr-general-x4v3.pth")
    natural = load(src, "realesr-general-wdn-x4v3.pth")
    # la variante «wdn» toglie meno rumore: a metà strada si conserva la trama delle foto
    export(blend(clean, natural, 0.5), dst / "photo.onnx")
    export(clean, dst / "clean.onnx")
    export(load(src, "realesr-animevideov3.pth"), dst / "art.onnx")
