# NitroJackpot: instrukcja dla agenta

Mod do gry **Car Mechanic Simulator 2027** (Demo, docelowo pełna gra; Unity 6000.3, **IL2CPP**, MelonLoader 0.7.2, net6). **Kasyno online `nitrojackpot.com`** w przeglądarce BlastCoreOS: żetony kupowane i sprzedawane za pieniądze z konta **Redline Bank**, ustawienie szczęścia, gry: **blackjack** (pierwszy), **jednoręki bandyta** z autem jako główną wygraną, **ruletka**, **poker**. Stan zapisuje się razem z zapisem gry, bez limitów stawek. Rola w grze: money sink, ale z wartościowymi wygranymi. Nazwa i projekt użytkownika; **oryginalny opis użytkownika: `Docs/Design/vision.md` (źródło prawdy dla celów).**

- **Z użytkownikiem rozmawiaj po polsku.** Krótko i konkretnie.
- **Teksty widoczne dla gracza i logi moda po angielsku. Komentarze w kodzie po polsku.** Dokumenty w `Docs/` po polsku.
- **Nie zgaduj.** To IL2CPP: zrzut gry ma tylko sygnatury. Nazwy bierz ze zrzutu, z kodu BlastCoreOS albo z kompilacji (`Scripts/_build_check.sh`); zachowanie sprawdzaj skryptem REPL.
- **Nazwa "CMS2026" w modach użytkownika to nie błąd do poprawiania** (`_CMS2026_UITK_Framework`, `CMS2026UITKFramework`, folder gry "Car Mechanic Simulator 2026 Demo"). Nazwą gry jest 2027 (`MelonGame`, opisy dla graczy).

## Gdzie co jest

| Ścieżka | Co tam jest |
|---|---|
| `*.cs` (root) | Kod moda, płasko. Stan i plan plików: `Docs/Design/architecture.md` (✔ = istnieje). |
| `Scripts/` | `_build_check.sh` (kompilacja bez gry), `_check.sh` (sprawdzenie skryptu REPL), skrypty `probe_*.cs` / `try_*.cs`. **Wyłączone z kompilacji w csproj.** |
| `Docs/Design/vision.md` | Oryginalny tekst użytkownika i tabela wymagań W1–W13. |
| `Docs/Design/site.md` | Strona: adresy, szkielet, kolory (czerwony, fioletowy, złoty), co ma wciągać. |
| `Docs/Design/games.md` | Zasady i UI gier, rysowanie kart. |
| `Docs/Design/economy.md` | Żetony i bank, zapis z grą, szczęście (bonus %), auto tygodnia, **odbiór auta (5 dni, Claim, Claimed!)**. |
| `Docs/Design/assets.md` | Lista grafik (nazwy plików), techniki (warstwy, maski, 9-slice). |
| `Docs/Design/promty/` | Prompty do grafik (jeden plik = jeden prompt), `README.md` = mapa komórek siatek na pliki, `poprawka.md`, `uzupelnienie/`. Komplet grafik już jest w `Resources/Images` (123 pliki + `avatars/male`, `avatars/female`). |
| `Docs/screens/` | Zrzuty ekranu od użytkownika (opisane w `History/log.md`). |
| `Archive/` | Nieużywane grafiki (kopie z `Resources/Images`, lista w `Archive/README.md`). Nie wchodzą do paczki. |
| `CHANGELOG.md`, `Docs/NexusOpis.md` | Lista zmian i opis Nexusa (BBCode). |
| `Docs/Design/architecture.md` | Plan plików, przepływ, zależności. |
| `Docs/Research/Plan.md` | Pytania badawcze R1–R9 (animacja UITK, miniatury gry, spawn auta, tydzień gry). |
| `Docs/BACKLOG.md`, `playtestGoals.md`, `Release.md`, `ZADANIE.md`, `History/` | Jak w TheBucket i OXL. |

**Nie czytaj i nie zmieniaj:** `bin/`, `obj/`, `.vs/`, `.git/`, `*.sln`, `logo.png`. `NitroJackpot.csproj` tylko, gdy zadanie tego wymaga.

### Wiedza wspólna (tylko odczyt, w innych repo użytkownika)

| Plik | Co tam jest |
|---|---|
| `C:\Users\usmat\source\repos\BlastCoreOS\Docs\Design\modules.md` | **Publiczne API BlastCoreOS** dla modułów i jego historia. Czytaj przed każdą zmianą integracji. |
| `C:\Users\usmat\source\repos\BlastCoreOS\Docs\Design\bank.md` | Bank Redline: `BlastCoreBankAPI` (sekcja 6: `TryCharge`, `Credit`, `GetAvailable`), zasady pieniędzy, zapis z grą. |
| `C:\Users\usmat\source\repos\BlastCoreOS\Docs\Design\web.md`, `ui.md` | Przeglądarka (adresy, podstrony, `Refresh`, `SetContentHeight`, przewijanie) i zasady UI. |
| `C:\Users\usmat\source\repos\BlastCoreOS\Docs\Design\mail.md` | Poczta (`BlastCoreMailAPI`), np. mail o wygranym aucie. |
| `C:\Users\usmat\source\repos\BlastCoreOS\Docs\Research\Ecosystem.md` | Gra, loader, mody użytkownika, Framework, Konsola. **Najnowsza.** |
| `C:\Users\usmat\source\repos\BlastCoreOS\Docs\Research\GameInternals.md` | Wiedza o grze 2027. Tylko grepem. |
| `C:\Users\usmat\source\repos\BlastCoreOS\Docs\Research\Parking.md` | Parking gry (gdzie stawiać auto-nagrodę). |
| `C:\Users\usmat\source\repos\CMS2026_OXL\` | **Wzór strony w BlastCoreOS:** `OXLSite.cs` (88 KB, grepem i zakresami), `OXLSaveSlot.cs` (zapis per slot), `GameBridge.cs` (spawn kupionego auta), `OXLUi.cs` (obrazki z `Resources`), `Docs/Design/site.md`, `geminiPromptOXL.md`. |
| `C:\Users\usmat\source\repos\TheBucket\` | Wzór małego moda i warsztatu (CLAUDE.md, Scripts, Docs). |
| `C:\Users\usmat\source\repos\GlideRail\Docs\Research\Repl.md` | Skrypty REPL: szablon, pułapki. |
| `C:\Users\usmat\source\repos\GlideRail\Docs\Design\decisions.md` | Sekcja o `CursorManager`. |

### Poza repo (tylko odczyt)

| Ścieżka | Co to jest |
|---|---|
| `C:\Users\usmat\source\repos\BlastCoreOS\` | PC w grze z przeglądarką i bankiem, **twarda zależność**. Kod API: `07 WebBrowser/`, `11 Bank/`, `09 AutoFreaks/BlastCoreGameDataAPI.cs`. **Nie edytuj.** Potrzebna zmiana = `Docs/BACKLOG.md` "Prośby do innych repo" + raport. |
| `C:\Users\usmat\source\repos\cms2027assembly\` | Zrzut `Assembly-CSharp` gry 2027 (tylko sygnatury). Duże pliki tylko grepem. |
| `C:\Users\usmat\source\repos\_CMS2026_UITK_Framework\`, `…\CMS2026-Simple-Console\` | Framework UI (API: `BasicAPI.md`, `ProAPI.md`) i konsola. **Nie edytuj.** |
| `C:\Program Files (x86)\Steam\steamapps\common\Car Mechanic Simulator 2026 Demo\` | Gra. `Mods/NitroJackpot/Resources/Images/` (grafiki od użytkownika, `assets.md`), `MelonLoader/Latest.log`. **Nie zmieniaj niczego w folderze gry.** |

Zakazy edycji poza repo są też w `.claude/settings.json`. Nowe repo w tabelach = nowy wpis deny.

## Jak szukać (oszczędnie)

1. Po zimnym starcie: ten plik, **pierwsza linia `Docs/ZADANIE.md`** (`[ … ]`, wiadomość użytkownika, ma pierwszeństwo), to, co zadanie wskazuje.
2. Integracja z BlastCoreOS: `modules.md`, potem wzór w OXL (grep), potem kod BlastCoreOS.
3. Gra: zrzut grepem; gdy sygnatura nie wystarcza, skrypt REPL w `Scripts/`. Wyniki do `Docs/Research/Plan.md`.

## Twarde zasady moda (naruszenie = mod się nie włączy albo psuje grę lub pieniądze)

1. **`MelonGame`** "Car Mechanic Simulator 2027 Demo" i "Car Mechanic Simulator 2027", inaczej MelonLoader odrzuca mod.
2. **Typy gry z interop** (`Il2CppCMS.*`, `Il2Cpp.*`). Nazwy po stringach i refleksja: potwierdź w zrzucie albo skryptem, wywołanie w `try/catch` z logiem.
3. **Pieniądze tylko przez bank Redline** (`BlastCoreBankAPI`, nigdy saldo gry). **Żetony zmieniane w jednym miejscu** (`NJWallet`), każda zmiana z logiem kwoty i od razu w pliku. Kupno/sprzedaż żetonów to transakcja: przy błędzie banku nic nie znika i nic nie powstaje.
4. **Zakład i wynik zapisane przed animacją.** Animacja tylko pokazuje wynik. Zamknięcie strony w trakcie nie cofa zakładu i nie gubi wygranej (`economy.md` 2.3).
5. **Zapis razem z grą:** dane w `BlastCoreProfileStorage.DataRoot/NitroJackpot/`, czytane dopiero przy `IsReady` (wzór `OXLSaveSlot.cs`). Format tekstowy, `InvariantCulture`, nowe pola opcjonalne. Nieznane wpisy pomijać, nie wywracać wczytania.
6. **Auto-nagroda:** "CLAIMED!" dopiero po sprawdzeniu, że auto stoi w grze; potem żadnej drogi do ponownego spawnu. Tylko wersje z `StockEngineAvailable = true` (inne psują zapis gry). `economy.md` 5.
7. **Szczęście:** Realism nie ma żadnego wpływu na losowanie. Każde użycie "drugiego losu" logowane.
8. **Unity API tylko na głównym wątku. Sesja w scenie z "garage".** Bez statycznych referencji do obiektów gry przez zmianę sceny. Panele frameworka bilansują `CursorManager` (wzór `GlideRail/GlideUi.cs`).
9. **UI: angielski, ASCII, bez emoji i symboli Unicode** (font UI Toolkitu rysuje je jako kwadraty; kolory kart z obrazków, `games.md` 5). Strona działa bez żadnej grafiki z `Resources` (zapas rysowany kodem).
10. **`Scripts/**` nie trafia do DLL.** Brak tymczasowych flag testowych; jeśli musisz dodać, wpisz do `Docs/Release.md`.

## Zasady kodu

- C# bez łamania argumentów w nowym kodzie (jedna linia, nawet długa). LangVersion 10, net6.0, `Nullable` wyłączone. Kwoty zawsze `long`.
- **Logika gier bez Unity** (czyste klasy), żeby dało się ją symulować i sprawdzać RTP offline.
- Zmiany w rozmowie: zmieniona metoda w całości; kilka linii z 2 liniami kontekstu; >2 miejsca = cały plik. Przy pracy agentowej edytuj pliki i wypisz zmiany.
- Pełne ścieżki plików. Komentarze po polsku, mówią "dlaczego" i "co gracz widzi".
- Logi `[NJ]` / `[NJ:TAG]` po angielsku z konkretnymi wartościami (tagi: `WALLET`, `SAVE`, `LUCK`, `BJ`, `SLOTS`, `ROUL`, `POKER`, `PRIZE`, `IMG`).
- Bez myślników w tekstach dla gracza. Nie zostawiaj martwego kodu.

## Test w grze (Agent Bridge, Simple Console 1.4.0+)

Instrukcja: `C:\Users\usmat\source\repos\CMS2026-Simple-Console\Docs\AgentBridge_ForAgents.md`, zasady REPL: `C:\Users\usmat\source\repos\CMS2026-Simple-Console\REPL_CONTEXT.md`.

`G=C:/Users/usmat/source/repos/CMS2026-Simple-Console/Scripts/game.sh`

| Co | Wywołanie |
|---|---|
| Stan gry | `bash $G status`: `inGame:true` = garaż, testuj sam. W `mods` musi być `NitroJackpot` z wersją z `MelonInfo`. |
| Skrypt REPL | `bash $G eval C:/Users/usmat/source/repos/NitroJackpot/Scripts/<nazwa>.cs` (najpierw `bash Scripts/_check.sh Scripts/<nazwa>.cs`) |
| Krótki kod | `bash $G evals 'Print(Time.timeScale.ToString());'` |
| Komenda konsoli | `bash $G cmd "help"` (planowane `nj_status`, `nj_chips`, `nj_luck`) |
| Log konsoli | `bash $G log <logCursor>` |

- `ok:false` = treść w `errors`. **Jedno żądanie naraz.** Logi `[NJ…]` czytaj grepem z `Latest.log`.
- `probe_*.cs` tylko czytają, `try_*.cs` zmieniają stan gry (bank, żetony, spawn auta). **Przed pierwszym `try_*` zapytaj i poproś o zapis gry.**
- Nie widzisz ekranu: wygląd strony, kart, animacji ocenia użytkownik (goal `UA:`).
- **Po buildzie gra musi być zrestartowana.** Nie uruchamiasz gry sam: poproś o zamknięcie, build w VS, uruchomienie i czekaj na `status`.
- Brak odpowiedzi albo `Agent Bridge is off` = poproś o uruchomienie gry przez Steam i `agent_bridge on`, potem `agent_bridge confirm`.

Gdy Bridge nie działa: poproś o `runfile C:\Users\usmat\source\repos\NitroJackpot\Scripts\<nazwa>.cs` (zawsze pełna ścieżka, komenda `runfile`), wynik w `Latest.log` (prefiks `[CMS2027_Simple__Console]`).

## Przebieg pracy

Zadanie w `Docs/ZADANIE.md` (`/zadanie`) albo w rozmowie → projekt w `Docs/Design/` (bez kodu, w tej samej partii co decyzja) → zmiana + goal w `playtestGoals.md` → `bash Scripts/_build_check.sh` → użytkownik buduje w VS (gra zamknięta, `CopyToMods`) → test (agent przez Agent Bridge, wygląd ocenia użytkownik) → `Latest.log` grepem po `[NJ` i numerach goali → wnioski do `Docs/Design/`, wiedza do `Docs/Research/`, wpis w `History/log.md`. Duże zadania w etapach, po etapie czekaj na "dalej". Nowa decyzja użytkownika wygrywa: zaktualizuj dokument z datą. Nie commituj bez prośby. Bez artefaktów i dokumentów Google: wszystko w plikach projektu. Brak pliku = zapytaj.

## Stan projektu

**2026-12-02: wydana wersja 1.0.0** (`MelonInfo` 1.0.0, `CHANGELOG.md`, `Docs/NexusOpis.md`, `Docs/Release.md`). Zapis i wczytanie gry pozwala cofnąć przegraną: znane i przyjęte, nie naprawiamy (`economy.md` 2.2).

**2026-12-01: kasyno działa w grze.** Lobby, kasa (żetony za Redline), Settings (szczęście, DISPLAY), blackjack, sloty "Nitro Reels" z autem tygodnia i stroną `/prizes` (auto wygrane i odebrane w teście), ruletka (koło z klatek), poker Texas Hold'em z 5 botami. Wszystko zapisuje się z grą (`wallet.txt`, `settings.txt` w `DataRoot/NitroJackpot/`). Ostatnio dodane i czekające na test: kwoty w CR obok żetonów (domyślnie ON) i ukryte style botów (G50, G51). Otwarte goale: `Docs/playtestGoals.md`. Następny krok: testy otwartych goali, potem E6 (`Docs/ZADANIE.md`).

Najważniejsze decyzje użytkownika (pełna lista i daty: `Docs/ZADANIE.md`): 1 żeton = 100 CR (pytanie o 1:1 otwarte, agent odradza); szczęście +0/+15/+40% jako waga dobrych wyników; Settings pod zębatką, nie w menu; sloty: spin 10 żetonów, tabela żetonów i darmowych spinów z `games.md` 2, auto 1 na 1000 spinów, bez blokady spamowania (ruletka ma blokadę); poker: awatary z `Resources/Images/avatars`, pauza z CONTINUE; sprzedaż żetonów bez popupu banku czeka na `CreditSilent` w BlastCoreOS.

Pułapki gry (sprawdzone): `style.rotate` niedostępny (R1), animacje tylko przez `NJAnim` z `OnUpdate` (R2), każdy `TextField` przez `BlastCoreTheme.FixTextInput` (R9), `ScaleMode` wymaga referencji `UnityEngine.IMGUIModule` (jest w csproj). Logika gier (`Blackjack`, `SlotsMath`, `Roulette`, `PokerEval`, `Poker`, `NJRandom`) jest bez Unity: symulacje offline to projekty dotnet w scratchpadzie kompilujące te pliki (opisy wyników w `games.md`).