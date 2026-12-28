"""Baut windows/pakete/snppr-<Version>-windows.zip mit einem gleichnamigen Ordner darin (snppr.exe, LIESMICH.txt; braucht das .NET SDK)."""
import pathlib, re, subprocess, tempfile, zipfile

hier = pathlib.Path(__file__).resolve().parent
version = re.search(r"<Version>(.*?)</Version>", (hier / "quelle/snppr.csproj").read_text("utf-8")).group(1)
ziel = hier / "pakete" / f"snppr-{version}-windows.zip"
ziel.parent.mkdir(exist_ok=True)
with tempfile.TemporaryDirectory() as bau:
    subprocess.run(["dotnet", "build", str(hier / "quelle/snppr.csproj"), "-c", "Release", "-o", bau, "-v", "q"], check=True)
    with zipfile.ZipFile(ziel, "w", zipfile.ZIP_DEFLATED) as z:
        z.write(pathlib.Path(bau) / "snppr.exe", f"{ziel.stem}/snppr.exe")
        z.writestr(f"{ziel.stem}/LIESMICH.txt", (hier / "LIESMICH.txt").read_text("utf-8").replace("\n", "\r\n").encode("utf-8-sig"))
print(ziel)
