# DJ GOP Ovidiu Mixer Digital Profesional

**Creat și dezvoltat de GOP Ovidiu — Decembrie 2026**  
Aplicație nativă Windows (C# .NET 8, Windows Core Audio / WASAPI).

## Funcționalități principale
- **Până la 10 plăci de sunet de ieșire** detectate automat din Windows (afișate în secțiunea de jos).
- **Toate dispozitivele de intrare / Recording** (Microfon, Line-In/AUX, Stereo Mix etc.) afișate în secțiunea de sus.
- **Buton ON/OFF „Afișează neconectate”** — afișează și intrările/ieșirile unde nu este introdus jack-ul (`Unplugged`), marcate vizual ca inactive.
- **Fadere lineare verticale de studio** cu **VU-metre stereo (L / R) pe ambele părți**, orientate vertical:
  - 60% Verde (bază)
  - 20% Galben
  - 10% Portocaliu
  - 10% Roșu (vârf) + indicator Peak Hold.
- **Rutare audio (Line-In/AUX, Stereo Mix, Microfon)** — buton `→ Rutează` pe fiecare intrare pentru a trimite sunetul către una sau mai multe plăci de sunet de ieșire.
- **Boost Microfon** — detectează boost-ul hardware dacă driverul îl expune, plus slider de gain digital (`0 → +20 dB`) pentru semnalul rutat.
- **EQ pe 10 benzi (ON/OFF)** cu până la **5 preseturi salvabile per placă de sunet**.
- **Volum per aplicație** pe fiecare placă de ieșire — buton `Aplicații` care deschide controlul de volum și Mute pentru fiecare program care folosește acea placă (Chrome, Spotify, VLC, Discord, DJ Studio etc.).
- **Auto-Ducking (Talkover) ON/OFF** per placă de ieșire — reduce automat volumul când vorbești la microfon, cu valori selectabile: **5%, 10%, 15%, 20%, 25%, 30%, 35%**.

## Cum compilezi fișierul `.exe` pe GitHub
1. Încarcă toate fișierele din această arhivă într-un repository GitHub.
2. Intră în tab-ul **Actions** → **Build Native Windows EXE (C# .NET 8)** → **Run workflow**.
3. După ~2–3 minute, descarcă artefactul **`DJ_GOP_Ovidiu_Mixer_Digital_Profesional_v1.0_EXE`**.

## Cum compilezi local (Windows)
1. Instalează [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).
2. Rulează `build_local.bat`.
