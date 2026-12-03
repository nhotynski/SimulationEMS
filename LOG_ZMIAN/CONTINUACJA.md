# Handoff projektu: Industrial Conveyor Simulator

Data notatki: 2026-11-11

## Po co jest ten plik

Przeczytaj tę notatkę na początku kolejnej sesji. To jest stan prac i historia problemów z tej rozmowy. Użytkownik oczekuje działania sprawdzonego w otwartym Unity, nie tylko informacji, że zewnętrzny build przechodzi. Nie powtarzaj bez potrzeby szerokiego mapowania projektu. Przed każdą poprawką zbierz jeden konkretny błąd lub objaw, a po poprawce wykonaj bezpośrednią walidację.

## Cel projektu

Zbudować w Unity 6 działający symulator przemysłowego przenośnika podwieszanego z zamkniętym torem, wieloma wózkami/zawieszkami, niezależnym sterowaniem napędami, diagnostyką runtime i możliwością obserwacji sceny. Najważniejsze kryterium użytkownika: funkcja ma działać w uruchomionej scenie Play Mode, nie tylko kompilować się.

## Pierwotny plan i wykonane fazy

1. **Tor parametryczny**: definiowanie odcinków prostych i łuków, walidacja zamknięcia i przecięć, próbkowanie pozycji i ramy toru, generowanie wizualizacji oraz edytor konfiguracji.
2. **Typy i zawieszenie**: definicje typów wózków jako ScriptableObject, wizualne prefabrykaty i niezależne próbkowanie przedniego/tylnego koła na torze.
3. **Symulacja ruchu**: manager z krokiem stałym, niezależnymi prędkościami docelowymi, bezpieczeństwem odstępów dla różnych długości wózków oraz sterowaniem zatrzymaniem.
4. **HMI i scena demonstracyjna**: diagnostyka runtime z pozycją i prędkością, zmiana prędkości, dodawanie/usuwanie typów i sterowanie kamerą.

Architektura ruchu jest kinematyczna, bez Rigidbody: `TrackPath` jest źródłem prawdy, a zawieszenie wyznacza world-space z próbek toru.

## Najważniejsze pliki

- `Assets/_Project/Scripts/Track/TrackGeometryBuilder.cs`, `TrackPath.cs`, `TrackConfiguration.cs`: matematyczny tor, walidacja i próbkowanie.
- `Assets/_Project/Scripts/TrackGenerator/TrackVisualization.cs`: generowanie szyn i podpór.
- `Assets/_Project/Editor/TrackConfigurationEditor.cs`: inspektor konfiguracji i podgląd.
- `Assets/_Project/Scripts/TrolleyTypes/TrolleyTypeDefinition.cs`: parametry typu wózka.
- `Assets/_Project/ScriptableObjects/TrolleyTypes/TrolleyType_3m.asset`, `TrolleyType_5m.asset`, `TrolleyType_7m.asset`: dostępne typy.
- `Assets/_Project/Scripts/Suspension/TrolleySuspension.cs`: pozycjonowanie wizualizacji zawieszki i zmiana typu/pozycji runtime.
- `Assets/_Project/Scripts/Movement/TrolleySimulationManager.cs`: inicjalizacja, symulacja, odstępy, dostępne typy oraz API dodawania/usuwania/przesuwania.
- `Assets/_Project/Scripts/Movement/TrolleyData.cs`, `TrolleyDriveModel.cs`: stan runtime i kinematyka.
- `Assets/_Project/Scripts/HMI/TrolleyClickProbe.cs`: właściwy, aktywny panel IMGUI.
- `Assets/_Project/Scripts/HMI/TrolleyDiagnosticWindow.cs`: stary UI Toolkit, komponent sceny jest wyłączony.
- `Assets/_Project/Scripts/HMI/TrolleyDiagnosticOverlay.cs`: stary overlay, komponent sceny jest wyłączony.
- `Assets/_Project/CameraControl/TrolleyCameraController.cs`: nowy kontroler kamery. Jest poza `Scripts/Project.Simulation.asmdef`, celowo w domyślnym `Assembly-CSharp`, aby korzystać z Input System bez błędu referencji.
- `Assets/_Project/Scenes/TrackTestScene/TrackTestScene.unity`: scena testowa, trzy początkowe wózki, manager, typy i kamera.
- `Assets/_Project/Tests/Editor/TrolleyMovementTests.cs`: testy EditMode.

## Aktualne zachowania UI i symulacji

- Panel diagnostyczny otwiera się wyłącznie przyciskiem w prawym górnym rogu. Centralny przycisk został usunięty.
- Panel jest IMGUI, ma nieprzezroczyste tła i obsługuje pozycję, prędkość rzeczywistą/docelową, `SET`, `MOVE`, `DEL` oraz dodanie wózka wybranego typu.
- Dostępne typy: 3 m, 5 m i 7 m. Scena ma serialized array `availableTrolleyTypes`; manager ma też fallback edytorowy, który ładuje znane ścieżki assetów, a następnie szuka `TrolleyTypeDefinition` przez AssetDatabase.
- `ADD` wyświetla potwierdzenie z ID/pozycją, przewija listę do nowego wpisu i zapisuje wyjątek w Console. Domyślna pozycja jest szukana w najluźniejszym miejscu toru.
- `MOVE` przyjmuje odległość w metrach wzdłuż zamkniętego toru, zatrzymuje zawieszkę w nowym miejscu i odrzuca pozycje powodujące kolizję.
- `DEL` usuwa aktywny runtime wózek; ostatniego wózka nie da się usunąć.
- Zmiana liczby przez manager tworzy/ukrywa zawieszki; limit 1–100.
- `Application.runInBackground = true` jest ustawiane w `TrolleySimulationManager.Awake`, aby symulacja działała, gdy Unity straci fokus.
- Kamera: `W/S` idzie w pełnym kierunku patrzenia (także składowa pionowa), `A/D` strafuje poziomo, `Shift` przyspiesza, prawy przycisk myszy + ruch myszy obraca widok. Kursor jest blokowany wyłącznie podczas trzymania RMB.
- W scenie startowy kąt kamery to 45° w dół (położenie 40, 27, 100; yaw -90°). Ograniczenie minimalnej wysokości kamery zostało dodane, ale następnie usunięte po korekcie użytkownika: użytkownik mówi, że nie zjeżdża poniżej toru.

## Problemy napotkane i rozwiązania

- W Unity pojawił się `CS0111` dla zdublowanego `ToggleFromClickProbe` w `TrolleyDiagnosticOverlay.cs`. Duplikat został usunięty.
- Później Play Mode blokował `CS0234`: `UnityEngine.InputSystem` nie był referencją custom `Project.Simulation.asmdef`. Dodawanie referencji do asmdef nie rozwiązało kompilacji Unity. Ostateczne rozwiązanie: kontroler kamery przeniesiony do `Assets/_Project/CameraControl`, poza folder asmdef. `Project.Simulation.asmdef` ma pustą listę referencji. Zwykły build po regeneracji csproj i batchowa kompilacja Unity przechodziły.
- Zegar środowiska był rozbieżny z datami timestampów w `Library`; Unity nie zawsze zauważało pliki. Jednorazowo przestawiono timestamps zmienionych assetów, a następnie uruchomiono batchową kompilację Unity. Nie zmieniano zegara systemowego i nie kasowano Library.
- UI Toolkit nie reagowało stabilnie. Ostateczny panel jest rysowany przez IMGUI w `TrolleyClickProbe`; stare komponenty w scenie są wyłączone.
- Użytkownik zgłosił `No trolley types configured` po kliknięciu `ADD`. Dodano w managerze fallback do załadowania assetów 3/5/7 m. Kod jest w repo, ale runtime `ADD` nie został później potwierdzony przez użytkownika. Przy wznowieniu sprawdź panel i Console, nie zakładaj, że działa tylko dlatego, że build przeszedł.
- Pierwsza diagnoza szarego obszaru jako zejścia pod tor była błędna. Użytkownik wyjaśnił, że nie schodzi pod tor. W scenie nie znaleziono obiektu podłoża; szarość to dolna część tła/skyboxa, a tory były przy horyzoncie. Limit wysokości kamery usunięto; zamiast niego zwiększono pitch startowy do 45°.
- Batch Unity został uruchomiony z `-batchmode -quit`; po zakończeniu proces zamknął się. Nie zabijaj aktywnej instancji Unity siłą. W ostatnim stanie Unity Editor GUI nie działał; Unity Hub został.

## Testy i walidacja

- Wcześniejszy stan: 21/21 testów Unity EditMode przechodziło przed ostatnimi zmianami HMI/kamery.
- Dodano testy `SimulationManager_ResizesTrolleyFleetAndRebuildsDriveBuffers` i `SimulationManager_AddsMovesAndRemovesSelectedTrolleyType`; dodana została też asercja liczby typów.
- `dotnet test Assembly-CSharp-Editor.csproj --no-build` nie uruchamia testów Unity, tylko kończy się bez test-runnera. Nie raportuj tego jako wykonanych testów.
- Ostatni znany `dotnet build Assembly-CSharp-Editor.csproj` po zmianie ruchu kamery: sukces, 23 istniejące ostrzeżenia `CS0649` o polach serializowanych.
- Batchowa kompilacja Unity po przeniesieniu kontrolera do `Assembly-CSharp`: `Scripting: successfully reloaded assembly`, `Batchmode quit successfully invoked`, brak błędów w wyjściu sprawdzonym wtedy. Późniejsze zmiany: pełny kierunek W/S, usunięcie limitu wysokości i zmiana startowego pitcha 25°→45° zostały sprawdzone przez dotnet build, ale nie batch-compilowane po raz kolejny.

## Stan do wznowienia i plan następnej sesji

1. Otwórz projekt w Unity Hub (`C:\Users\PLRADHON\My project`) na Unity `6000.6.8f1`; poczekaj na import/kompilację. Otwórz scenę `Assets/_Project/Scenes/TrackTestScene/TrackTestScene.unity` i sprawdź Console.
2. Jeśli pojawi się błąd, napraw pierwszy bieżący błąd z Console/`Editor.log`; nie opieraj diagnozy na starych liniach logu. Potwierdź timestamp `Library/ScriptAssemblies/Assembly-CSharp.dll` i nowy `Assembly-CSharp.csproj` po imporcie.
3. W Play sprawdź kamerę: początkowy widok 45° w dół, `W/S` w pełnym kierunku patrzenia, `A/D` poziomo, `Shift` szybciej, RMB-look.
4. Otwórz prawy panel. Sprawdź czy dropdown pokazuje 3 m/5 m/7 m oraz czy `ADD` dodaje, przewija do nowego wiersza i pokazuje potwierdzenie. Przy `No trolley types configured` sprawdź `TrolleySimulationManager.AvailableTrolleyTypes` i log `Loaded 3 trolley types from project assets.`.
5. Zweryfikuj `MOVE`, `SET`, `DEL` w runtime oraz czy praca w tle działa po przełączeniu fokusu.
6. Uruchom testy EditMode przez Unity Test Runner (nie `dotnet test`) i odnotuj rezultat.

## Ważne dla kolejnej sesji

- Zacznij od tej notatki i aktualnego Console; użytkownik jest zmęczony powtarzaniem kroków i ogólnymi instrukcjami.
- Nie twierdź, że funkcja działa w Play, dopóki nie ma runtime potwierdzenia. Rozróżniaj build .NET, kompilację Unity i test działania w scenie.
- Zachowuj istniejące pliki i zmiany użytkownika; nie czyść `Library`, nie resetuj Git i nie ubijaj Unity siłą.

## Aktualizacja: kadr toru i zoom

Użytkownik pokazał kadr z dużym szarym obszarem i tylko fragmentami szyn. Diagnoza zejścia kamery pod tor była błędna; użytkownik potwierdził, że tak się nie dzieje. W scenie nie znaleziono obiektu podłoża, a `RenderSettings.m_SkyboxMaterial` wskazuje wbudowany skybox, którego dolna część wygląda jak jednolite szare podłoże.

Analiza rzutu: kamera jest ortograficzna. Przy `orthographic size: 35` i aspect 16:9 kadr obejmuje około 70 m wysokości i 125 m szerokości. Zamknięty tor ma w przybliżeniu 125 m rozpiętości X i 370 m Z, więc w kadrze mieścił się tylko fragment pętli. Szary obszar w czerwonym oznaczeniu to tło poza widoczną geometrią, a nie mesh zasłaniający tor.

Ostatnia poprawka:
- Dodano zoom kółkiem myszy dla kamery ortograficznej; zakres `orthographicSize` 20-240, czułość 0.22.
- `TrackTestScene` startuje teraz z `orthographic size: 120`, aby objąć pętlę w jej dłuższym wymiarze; kółkiem można przybliżyć zawieszki.
- Cofnięto błędny limit minimalnej wysokości kamery. Startowy pitch 45 stopni pozostaje.
- Build po dodaniu zoomu przechodził. Zmiana `orthographic size` w scenie została wykonana po tym buildzie i wymaga jeszcze sprawdzenia w Unity Play Mode.
- Po kolejnym zrzucie okazało się, że sam zoom 120 nie centrował całej pętli: kamera była przy `z=100`, a tor rozciąga się w przybliżeniu od `z=0` do `z=370`. Prawa część wypadała poza kadr. Sceniczna kamera została przesunięta do środka obwiedni toru `(x=47, y=27, z=185)`. Czerwone zaznaczenie pokazuje puste wnętrze pętli/skybox, nie przesłaniający obiekt.
- Użytkownik poprosił o podłogę. `TrackVisualization` generuje teraz trzeci submesh: nieprzezroczystą płaszczyznę na `y=-0.05`, obejmującą próbkowaną obwiednię toru z marginesem 30 m, z osobnym kolorem materiału. Materiał jest niszczony razem z pozostałymi wygenerowanymi zasobami przy przebudowie.
- Build po dodaniu podłogi: sukces, 23 istniejące ostrzeżenia `CS0649`. Wizualnego rezultatu podłogi w Unity Play Mode jeszcze nie potwierdzono; po otwarciu sceny `TrackVisualization` przebudowuje mesh w `OnEnable`/`OnValidate`.
- Pierwszy zrzut po dodaniu podłogi pokazał, że jej ciemny kolor zlewał się z dolnym skyboxem. Kolor podłogi zmieniono na jasny beton `0.58, 0.60, 0.57`; wartość i margines 30 m zapisano jawnie w scenie. Do sprawdzenia w Play Mode.
- Kolejny zrzut po ruchu kamery ujawnił krawędź skończonej podłogi: kamera wyjeżdżała poza margines 30 m i odsłaniała skybox. Margines zmieniono na 2000 m w domyślnej wartości `TrackVisualization` i jawnie w `TrackTestScene`.

Nie wracaj do wyjaśnienia „kamera jest pod torem” bez nowego dowodu. Najpierw sprawdź ortho size, aspect Game View, skybox i rzeczywiste rzutowanie toru.

## Aktualizacja: przyczyna pustego dołu kadru (near clip) - POTWIERDZONE przez użytkownika

Objaw: podłoga wyglądała na ucięta, dół widoku pusty/szary z ostrą krawędzią, niezależnie od rozmiaru podłogi (margines 30 m i 2000 m dawały ten sam efekt).

Przyczyna: kamera jest ortograficzna, wisi ok. 27 m nad ziemią i patrzy w dół pod 45°. W kamerze ortograficznej głębokość liczy się wzdłuż osi patrzenia, więc geometria obok/za pozycją kamery ma ujemną głębokość i była ucinana przez domyślny near clip plane (0.3). Nie był to problem podłogi, pozycji kamery ani skyboxa.

Poprawka (działa, użytkownik potwierdził): near clip plane = -2000, far clip plane = 4000.
- `TrolleyCameraController.Awake` ustawia `nearClipPlane`/`farClipPlane` kamery ortograficznej.
- `TrackTestScene` ma te same wartości zapisane w Main Camera.

Wskazówka na przyszłość: przy "znikającej geometrii" w kamerze ortograficznej najpierw sprawdź near/far clip plane, dopiero potem rozmiar obiektów i pozycję kamery. Nie wracaj do hipotezy "kamera pod torem".

Stan Git: projekt wypchnięty/do wypchnięcia do https://github.com/nhotynski/SimulationEMS (gałąź main). Folder `Nowy folder` (lokalny build gry) jest w .gitignore.

## Aktualizacja: build gry (Build And Run) - sceny i shadery

1. Build pokazywał domyślną scenę z magentową piłką: w Build Profiles była tylko `SampleScene`. Ustawiono `TrackTestScene` w `ProjectSettings/EditorBuildSettings.asset`.
2. Build kończył się `Failed` na kroku "Building scenes". Przyczyna: w `TrackTestScene` komponent `TrolleyDiagnosticOverlay` (fileID 1600000135) nie był wpisany w `m_Component` obiektu `Trolley Simulation Manager`. Dopisano go. Build po tej zmianie przechodzi i uruchamia grę (panel DIAGNOSTICS działa w buildzie).
3. W buildzie nie rysował się tor, podłoga ani wózki (tylko tło kamery i panel IMGUI). Podejrzana przyczyna (NIEPOTWIERDZONA w buildzie): `Shader.Find("Universal Render Pipeline/Lit")` zwraca null w playerze (shader wycięty), więc materiały nie powstawały. `Player.log` (`C:\Users\PLRADHON\AppData\LocalLow\DefaultCompany\My project\Player.log`) nie zawierał wyjątków.
4. Wpis URP/Lit w `GraphicsSettings.asset` został nadpisany przez otwarte Unity. NIE edytuj plików `ProjectSettings` ręcznie, gdy edytor jest uruchomiony; zmiany zostaną utracone.
5. Poprawka: `Assets/_Project/Resources/ConveyorLit.mat` (shader URP/Lit, wchodzi do buildu przez Resources) oraz `ConveyorShaders.Lit` (`Scripts/Core/ConveyorShaders.cs`); `TrackVisualization` i `TrolleySuspension` używają jej zamiast `Shader.Find`. Kompilacja Unity i `dotnet build` OK. Do potwierdzenia: nowy Build And Run pokazuje tor, podłogę i wózki. Jeśli nie, następny krok to sprawdzić `Player.log` i przypisać materiał jako zasób w scenie (pole `railMaterial`).

Zasady pracy: po każdej zmianie dopisz ją tutaj i sprawdź `Logs/Editor.log` oraz `Player.log`, czy coś się nie wydarzyło (błędy kompilacji, wyjątki, zmiany plików przez Unity).

## Aktualizacja: pozycje w mm i żywa pozycja w panelu

- `TrolleyClickProbe`: wszystkie pozycje w panelu są teraz w milimetrach (ADD POSITION mm, ACTUAL POS mm, MOVE TO mm); model nadal liczy w metrach (konwersja ×0.001 przy ADD/MOVE).
- Nowa kolumna `ACTUAL POS mm` to etykieta tylko do odczytu, odświeżana co klatkę z `TrolleyData.SimulationPositionMeters`. Wcześniej jedna edytowalna kolumna była wypełniana raz i trzymała stare wartości (stąd "pozycja się nie aktualizuje").
- `MOVE TO mm` + `MOVE` przenosi zawieszkę (`MoveTrolleyToPosition`); pole nie jest nadpisywane w trakcie pisania.
- `dotnet build`: 0 błędów. Po edycji `Library/ScriptAssemblies` miało jeszcze starszy timestamp niż plik (Unity nie przekompilowało jeszcze). Niezweryfikowane w Play/buildzie.

## Aktualizacja: wysyłanie pozycji zawieszek po UDP (okno UDP CONFIG)

Nowe pliki: `Scripts/Communication/PositionTelegram.cs`, `Scripts/Communication/UdpPositionSender.cs`, test `Tests/Editor/PositionTelegramTests.cs`. Zmieniony: `HMI/TrolleyClickProbe.cs` (przycisk `UDP CONFIG [+]` na lewo od `DIAGNOSTICS`, osobne przesuwalne okno). `UdpPositionSender` dodaje się do obiektu managera w runtime (nic nie zmieniono w scenie).

Telegram (little-endian, stały rozmiar 1224 B = nagłówek 24 B + 100 rekordów x 12 B; nieużywane rekordy wyzerowane):
- Nagłówek: magic `CNVP` u32 (0x50564E43), wersja u16 (=1), liczba aktywnych rekordów u16, numer pakietu u32 (rośnie z każdym wysłanym pakietem), czas symulacji ms u32, długość toru mm u32, rozmiar rekordu u16 (=12), maks. rekordów u16 (=100).
- Rekord: id u16 (cyfry z `T-001`), typ u8 (długość korpusu w dm: 30/50/70), stan napędu u8 (`TrolleyDriveState`: 0 Ready, 1 Running, 2 Stopped, 3 EmergencyStopped, 4 Faulted), pozycja mm u32, prędkość mm/s i32.

Okno `UDP CONFIG`: wybór karty sieciowej (lista adresów IPv4 aktywnych kart + `Any`) wpisuje IP symulacji; pola `SIMULATION IP` (adres lokalny, do którego bindowane jest gniazdo, więc to wybiera kartę), `DESTINATION IP`, `DESTINATION PORT`, `INTERVAL ms` (10-2000); `START`/`RESTART`/`STOP`; licznik wysłanych pakietów i ostatni błąd. Ustawienia zapisują się w PlayerPrefs po START.

Implementacja: telegram jest odświeżany co klatkę w `Update` (na wątku głównym), a osobny wątek tła wysyła ostatni snapshot co zadany interwał (`Stopwatch` + `timeBeginPeriod(1)` na Windows, żeby 10 ms było osiągalne). Pozycje są więc tak świeże jak klatka symulacji; przy bardzo niskim FPS dane w pakietach się powtarzają.

Status: kod kompiluje się (kompilacja Simulation z nowymi plikami: 0 błędów; `dotnet build` Editor pokazuje stare błędy do czasu aż Unity przegeneruje csproj). NIE przetestowano w Unity ani przez rzeczywisty odbiór pakietów. Do zrobienia: otworzyć UDP CONFIG, START na `127.0.0.1:5000` i odebrać pakiet (np. prosty listener Python), uruchomić testy EditMode `PositionTelegramTests`.

Test na tym samym komputerze: DESTINATION IP `127.0.0.1`, port np. `5000`, odbiornik Python (`socket.SOCK_DGRAM`, `bind(("0.0.0.0", 5000))`, `struct.unpack_from("<IHHIIIHH", data, 0)` dla nagłówka i `"<HBBIi"` od offsetu `24 + i*12` dla rekordów) uruchomiony przed START. Adres źródłowy (SIMULATION IP) i docelowy muszą być z tej samej "strony": oba loopback albo oba LAN. Plik skryptu trzymaj poza `Assets`.

- UDP: błąd 'Żądany adres jest nieprawidłowy w tym kontekście' (WSAEADDRNOTAVAIL) wystąpił przy DESTINATION IP 0.0.0.0 oraz przy źródle na karcie LAN/Wi-Fi z celem 127.x. `UdpPositionSender.Begin` odrzuca teraz cel 0.0.0.0 i niezgodność loopback/sieć z czytelnym komunikatem. Na jednym komputerze: SIMULATION IP 0.0.0.0 lub 127.0.0.1, DESTINATION IP 127.0.0.1 (nie 127.0.0.0).

## Stan na koniec sesji (2026-11-11)

- Wireshark: UDP na ten sam komputer (DESTINATION IP `127.0.0.1`) łap interfejsem `Adapter for loopback traffic capture` (Npcap, typ BSD loopback), filtr `udp.port == 5000`. Do innego komputera: interfejs, którym wychodzi ruch (np. Wi-Fi). PuTTY nie odbiera UDP.
- Niezweryfikowane w Unity/buildzie: widoczność toru/podłogi/wózków w buildzie po zmianie na `ConveyorShaders`, kolumna `ACTUAL POS mm` i `MOVE TO mm`, faktyczna wysyłka UDP i odbiór pakietów, testy EditMode (`PositionTelegramTests`, testy ruchu).
- Git: zdalne repo `https://github.com/nhotynski/SimulationEMS.git` (`origin`, gałąź `main`). Wypchnięty jest tylko pierwszy commit i notatka near-clip; zmiany z buildu, panelu w mm i UDP są lokalne, niezacommitowane. Nie amenduj wypchniętych commitów.
- Pierwszy krok następnej sesji: otworzyć Unity, sprawdzić Console, zrobić Build And Run (scena `TrackTestScene`) i sprawdzić `Player.log`.

## Aktualizacja (2026-11-12): tor z zewnętrznego pliku Excel (.xlsm / .xlsx)

- Nowe: `Scripts/Track/TrackFileReader.cs` (zip+XML, bez bibliotek; makra ignorowane), `TrackLayoutReader.cs` (format WinMOD SIMLINE Layouter), `TrackSource.cs` (wybór/zapamiętanie pliku w PlayerPrefs `Track.FilePath`, cache, fallback), `HMI/NativeFileDialog.cs` (okno Windows "Otwórz plik"), `Tests/Editor/TrackFileReaderTests.cs`, szablon prostego formatu `Tracks/TrackTest.xlsx`. Zmienione: `TrackConfiguration.Create(...)`, `TrolleySimulationManager`, `TrolleySuspension`, `TrackVisualization` (w Play pobierają tor przez `TrackSource.Resolve(assetZeSceny)`), `TrolleyClickProbe` (przycisk `TRACK FILE`: BROWSE / LOAD TRACK / USE SCENE TRACK).
- Zachowanie: przy starcie wczytywany jest zapamiętany plik; brak lub błąd pliku -> `Debug.LogError` + fallback do assetu sceny (błąd widać w oknie TRACK FILE). `LOAD TRACK` waliduje plik (poprawny, zamknięty tor), zapisuje ścieżkę i przeładowuje scenę (wózki wracają na pozycje ze sceny, UDP trzeba uruchomić ponownie). W Edit Mode zawsze asset sceny.
- Format Layouter (pliki `Szyna1.xlsm`, `Szyna_poprawiona.xlsm`; nagłówek z kolumną `ConnPre`): tor = pierwszy element EMS bez poprzednika; idzie łańcuchem `ConnPre`; `EMS_Track` = prosta (Length mm), `EMS_CurveLeft/Right` = łuk (Angle°, Radius mm), zwrotnica `...In` -> wyjście Q0, `...Out` -> proste wyjście Q1 (brak Q1 = koniec toru); zwrotnica to prosta o długości `Length`; odgałęzienia (podłączone wstecz `I1/Q0`, Q0 zwrotnicy Out) i wiersze nie-EMS są pomijane. Nieobsługiwany element na trasie głównej (np. `EMS_TrackLift`) = błąd z nazwą elementu. Kolumny pozycji (PosOff*, RotRel) są ignorowane: tor startuje w (0,0,0), kierunek 0°.
- Prosty format (alternatywa): arkusze `Parameters` (Parameter/Value) i `Segments` (Label, Type, Length_m, Direction, Angle_deg, Radius_m); wykrywany automatycznie, gdy oba arkusze istnieją.
- Walidacja bez Unity (program konsolowy z atrapami typów, tymczasowy, poza repo): `Szyna_poprawiona.xlsm` i `Szyna1.xlsm` -> 40 segmentów, 518,627 m, zamknięcie z odchyłką 1,2 mm, kierunek 360°, brak samoprzecięć; szablon `TrackTest.xlsx` -> 11 segmentów, 1000 m, zamknięty. Kompilacja Simulation (tymczasowy csproj): 0 błędów, 0 ostrzeżeń.
- NIEZWERYFIKOWANE w Unity: kompilacja w edytorze, testy EditMode `TrackFileReaderTests`, okno TRACK FILE, dialog BROWSE, przeładowanie sceny, wygląd toru z pliku (kamera sceny jest ustawiona pod stary tor; zoom kółkiem 20-240, może wymagać przesunięcia). Początkowe pozycje wózków ze sceny muszą mieścić się na nowym torze.

## Aktualizacja (2026-11-12, wieczór): zwrotnice - tor jako graf

Obraz `track_przyklad.png` w katalogu projektu był tylko ilustracją układu; nic z niego nie jest generowane. Topologia pochodzi wyłącznie z pliku `.xlsm`.

- Model: `Track/TrackNetwork.cs` (`TrackNetwork`, `TrackEdge`, `TrackNode`, `TrackLocation`). Krawędź = odcinek toru między węzłami; węzeł = zwrotnica `…Out` (rozdzielenie, `Split`) lub `…In` (scalenie, `Merge`). Zwykła pętla (asset sceny lub prosty format Excela) to jedna krawędź-pierścień (`IsRing`), więc stare zachowanie i testy pozostają. `TrackNode.RequestOutIndex(i)` zgłasza zmianę (wykonana, gdy zwrotnica wolna), `ForceOutIndex` ustawia od razu. Domyślnie zwrotnica stoi na Q1 (prosto). Trasa główna = krawędź 0 prowadzona domyślnymi stanami.
- Czytnik Layoutera (`Track/TrackLayoutReader.cs`) buduje cały graf: elementy układa przez ConnPre/ConnExit/ConnEntry (łącze wprost lub wstecz `I1/Q0`), a wolne porty o tej samej pozycji (do 3 cm) i kierunku (do 2°) łączy sam (tak zamykają się pętle). Porty: Track/Curve `I0,Q0`; SwitchOut `I0 -> Q0` (łuk, odgałęzienie) lub `Q1` (prosta, długość `Length`); SwitchIn `I1` (prosta) i `I0` (łuk) `-> Q0`. Nazwy krawędzi: pierwszy element toru (np. `T1`, `T37`, `C41`, `T45`, `T51`). Nieobsługiwany typ EMS (np. `EMS_TrackLift`) lub element nieosiągalny = błąd z nazwą.
- `Szyna_poprawiona.xlsm` daje: 5 krawędzi (`T1` 504,5 m do S36, `T37` 14,2 m, `C41` 9,6 m, `T45` 12,4 m, `T51` 13,7 m - jedyny wolny początek, tor dosyłający do S44), 3 węzły (S36 scalenie, S40 rozdzielenie, S44 scalenie), obejście S40 -> C41 -> S44 -> T45 -> S36 jest drugą pętlą (36 m) dzielącą `T37` z pętlą główną (518,6 m).
- Ruch: `Movement/TrolleyTraffic.cs` (czysta logika, bez Unity). Wózek ma `Edge` + `SimulationPositionMeters` (metry na krawędzi) + `Trail` (poprzednie krawędzie, do tylnego koła). Lider = najbliższy wózek na aktywnej trasie (zwrotnice wg stanu); stop-linie: scalenie bez pierwszeństwa, koniec toru; reguła "nie blokuj skrzyżowania"; pierwszeństwo na scaleniu per kolumna (max 4 wózki, potem przekazanie rywalowi; także gdy czoło stoi); kontrola pojemności pętli (wjazd tylko, gdy w pętli jest miejsce na ciało + odstęp + 2 m rezerwy); zamek zwrotnicy, gdy wózek jest na niej (zmiana czeka). `TrolleySimulationManager`: `Network`, `Traffic`, `GetSwitches()`, `SetSwitchState(nazwa, 0|1)` (0 = Q0 odgałęzienie, 1 = Q1 prosto), `AddTrolley(typ, TrackLocation)`, `MoveTrolleyToLocation`, `GetSuggestedTrolleyLocation`; stare metody z jedną liczbą działają na trasie głównej / bieżącej krawędzi. `TrolleySuspension.UpdateSuspension(edge, metry, trail)` próbkuje przednie koło wzdłuż aktywnych zwrotnic, tylne wzdłuż przebytych krawędzi.
- HMI: okno `TRACK FILE` ma sekcję SWITCHES (przyciski wyjść, zielony = aktywne, pomarańczowy = oczekuje, LOCKED = wózek na zwrotnicy). Pozycje wózków w panelu: `krawędź:mm` (np. `T37:500`); na zwykłej pętli samo `mm`. W scenie etykiety zwrotnic/scaleń (`HMI/TrackSwitchIndicators.cs`). Kamera (`TrolleyCameraController.Start`) po wczytaniu pliku ustawia się na obwiednię toru.
- UDP: telegram wersja 2, 1692 B: nagłówek 28 B (jak v1 + `activeSwitches u16`, `maxSwitches u16`), rekord 16 B (`id u16, typ u8, stan napędu u8, krawędź u16, rezerwa u16, pozycja mm u32 NA KRAWĘDZI, prędkość i32`), po 100 rekordach 16 wpisów zwrotnic po 4 B (`id u16` z cyfr nazwy, `stan u8` 0=Q0 1=Q1, `flagi u8` bit0 zablokowana, bit1 zmiana oczekuje). Numer krawędzi = jej indeks (0 = trasa główna). `track length` w nagłówku = suma długości wszystkich krawędzi.
- Walidacja bez Unity (harness w katalogu sesji, nie w repo; te same pliki źródłowe + atrapy Unity): graf z `Szyna_poprawiona.xlsm`, symulacja z przełączaniem S40 co 30 s przez 12 min: 3-26 wózków (+ 2 na odgałęzieniach) bez kolizji brył i bez zakleszczeń; pętla zwykła (3 wózki) bez kolizji. GRANICA: przy ok. 30+ wózkach i długim utrzymaniu S40 na Q0 przepełnia się krótka pętla obejścia (36 m) i układ potrafi stanąć (zakleszczenie cykliczne przez dwa scalenia); przy 60 wózkach raz zaobserwowano zbliżenie brył w strefie scalenia. To nie jest sterowanie trasami per wózek: stan zwrotnicy dotyczy wszystkich wózków.
- Ręczne przestawianie WSZYSTKICH zwrotnic (UDP na razie bez zmian: wysyła tylko stan rozdzielenia S40): rozdzielenie (`…Out`) - wybór wyjścia Q0/Q1; scalenie (`…In`) - `AUTO` albo `only from <krawędź>` (`TrackNode.RequestInIndex(-1|i)`, `ManualInIndex`, API menedżera `SetSwitchState(nazwa, stan)`): wymuszony wlot ma stałe pierwszeństwo, pozostałe wloty czekają przed strefą scalenia, także gdy z wymuszonego nikt nie jedzie (wróć na AUTO). Zmiana czeka, aż żaden wózek nie jest w strefie ani nie zdąży już przed nią stanąć (`IsCommitted`). Panel: okno TRACK FILE -> SWITCHES, trzy wiersze (S36, S40, S44). Symulacja bez Unity z cyklicznym przełączaniem wszystkich trzech (6/12/20 wózków, 10 min): 0 kolizji; stany wymuszone bez ruchu z wlotu blokują drugi wlot (zamierzone).
- Pozycja = barcode (poprawka): w panelu jest TYLKO wartość barcode, nie ma już `krawędź:mm`. Kolumny `POSITION (barcode)` (na żywo), `MOVE TO (barcode)` i pole ADD to ta sama wartość: barcode pod czytnikiem wózka (środek + `BarcodeReaderMountingPositionMeters.z`). `MOVE`/`ADD` ustawiają wózek tak, by jego czytnik odczytał podaną wartość (`TrolleySimulationManager.TryResolveCenterFromBarcode`, `GetBarcode`, `GetBarcodeForCenter`; `TrackNetwork.TryFindBarcode`, `GetBarcode(TrackLocation)`). Nieistniejący barcode = komunikat błędu. Tor bez pasków (zwykła pętla ze sceny / prosty format) używa jako barcode odległości w mm po pętli. Wewnętrznie wózek nadal ma krawędź + metry (symulacja), ale nigdzie tego nie pokazujemy. Test bez Unity: barcode -> miejsce -> barcode bez rozbieżności (205 punktów na `Szyna_poprawiona.xlsm`, 41 na pętli bez pasków). UDP nadal wysyła krawędź + mm (świadomie nieruszane); do zmiany na barcode przy pracy nad UDP.
- Barcode (kody paskowe z kolumn `CodeStripStart01/Stop01` = DI/DJ i `…02` = DK/DL): wartości w mm, rosnące zgodnie z kierunkiem jazdy, interpolowane liniowo po elemencie. Zwrotnice mają dwa paski: 01 = łuk (Q0 w Out, I0 w In), 02 = prosta (Q1 w Out, I1 w In). `TrackEdge.GetBarcode(metry)`, `TrolleySimulationManager.GetBarcode(wózek)` (czytnik = środek wózka + `BarcodeReaderMountingPositionMeters.z` wzdłuż toru; -1 = brak paska), kolumna paska w panelu zastąpiona jedną kolumną POSITION (barcode). Weryfikacja na `Szyna_poprawiona.xlsm`: początek/koniec każdej krawędzi zgadza się z arkuszem. Skok wartości na łączeniach elementów (np. `S40`/`T1` 525924 -> 10000) wynika z danych. Uwaga: pasek 02 zwrotnicy S44 ma 1962 mm, choć jej prosta ma 1550 mm. UDP barcodu jeszcze nie niesie. Niezweryfikowane w Play.
- Numery wózków (`T-001`...) rysowane nad wózkami i poruszające się z nimi (`HMI/TrackSwitchIndicators.cs`, `DrawTrolleyNumbers`; pomarańczowy = stoi, czerwony = awaria). Zoom kamery: limity ortho size są teraz stałymi w kodzie (1,5-600 m); wcześniej scena miała zapisane `minimumOrthographicSize: 20`, które nadpisywało kod (to był powód, że nie dało się przybliżyć). Niezweryfikowane w Play. NIEZWERYFIKOWANE w Unity/Play: wygląd grafu (tor, podpory), etykiety, panel SWITCHES, ruch przez zwrotnice, testy EditMode (stare `TrolleyMovementTests` na pętli sceny + nowe `TrackFileReaderTests`, `PositionTelegramTests`), wysyłka UDP v2.
- Koniec dnia 2026-11-12: użytkownik potwierdził, że działa w Unity (wczytanie pliku, zwrotnice, numery wózków, zoom, pozycja jako barcode). Do zrobienia: UDP (pozycja jako barcode, stany scaleń S36/S44), sprawdzenie testów EditMode w Test Runnerze, sprawdzenie danych w arkuszu (T31/C30 nachodzą barcodem, pasek 02 S44 = 1962 mm), commit zmian (niezacommitowane).

## Aktualizacja (2026-11-13): wnioski z podręcznika LibEMS (WinMOD-SIMLINE_Manual_LibEMS_V8.0_(Wireframe)_en 1.pdf)

Tekst PDF wyciągnięto do pliku w katalogu sesji (`files/libems.txt`, 152 stron; rysunki, m.in. rozdz. 3.5 Code Strip i schematy portów, nie są w tekście).
- Potwierdzone: porty `I.0` (wejście) i `Q.0` (wyjście) wzdłuż kierunku jazdy; kąt elementu jest względny do poprzednika; następnik dostaje orientację od poprzednika. Zwrotnice prawe/lewe, In/Out: parametry `TrackLength In&Out&Straight`, `Angle`, `Radius`, `SwitchRange`, `SwitchZeroPosIndex` (0 = tor prawy, 1 = tor lewy), `CodeStripStart/End01` = tor LEWY, `CodeStripStart/End02` = tor PRAWY. `>$SwitchPos` online (mm; dodatnie = w prawo) to sposób sterowania zwrotnicą z symulatora/PLC.
- Poprawione w kodzie: (1) paski kodu zwrotnic wg lewy/prawy (wcześniej zawsze 01 = łuk, co było błędne dla zwrotnic prawych; dla lewych bez zmian, więc `Szyna_poprawiona.xlsm` daje te same wartości); (2) domyślny stan rozdzielenia z `SwitchZeroPosIndex` (brak wartości = 0 = tor prawy; na zwrotnicy lewej to prosta, jak dotąd); (3) `Length` zwrotnicy to `In Out Straight`: czytana jest długość prostej (trzecia wartość lub jedyna), niezerowe `In`/`Out` oraz `Straight = 0` (auto) dają błąd z nazwą elementu zamiast cichego złego odczytu.
- Do rozważenia później: `TrackLength` In/Out (odcinki proste przed/za łukiem odgałęzienia) i auto-długość prostej nie są obsługiwane; typ `EMS_Switch2Way*`, `3Way*`, `Parallel`, `Rotary`, `ShuttleLiftRotary`, `TrackLift`, `TrackLinear`, `Curve*InOut` też nie (zgłaszany jest błąd). Rozdz. 5 opisuje wózki EMS (4001-4024) - do przejrzenia przy dopasowaniu typów wózków i czytnika barcode.

## Aktualizacja (2026-11-13, później): zwrotnice wielotorowe, In/Out, windy i przesuwnice

Zrealizowano "na zapas" wszystko, co wcześniej zgłaszało błąd (rozwiązania wg rysunków z podręcznika LibEMS; użytkownik zapowiedział układ z windą do weryfikacji).
- `TrackLayoutReader.cs` przepisany na model odgałęzień (Branch). Obsługiwane: `EMS_SwitchLeft/Right In/Out` (`Length` = `In Out Straight` albo jedna wartość = prosta, odcinki In/Out łuku, prosta 0 = auto: największy wysięg łuków wzdłuż toru), `EMS_Switch2Way*` i `3Way*` (listy `Angle`/`Radius` "lewy prawy", `Length01`/`Length02` = In/Out odgałęzień, `Length` = prosta), `EMS_Curve*InOut` (In/Out z `Length01`), oraz węzły przełączane typu `Transfer`: `EMS_TrackLift` (`LiftRange`), `EMS_TrackLinear` (`LinearRange`), `EMS_SwitchParallel` (`ShuttleRange`), `EMS_SwitchRotary` (`RotaryRange`), `EMS_SwitchShuttleLiftRotary` (porty `I/Q` + cyfry [shuttle][lift][rotary], np. `Q110`; goły `I0`/`Q0` = pozycja pierwsza). Pozycja k = para portów I.k/Q.k; stan domyślny z `*ZeroPosIndex`. Pozycje bez podłączonego toru dostają krótkie odcinki-zaślepki (`X1.P1`).
- Wysokości: Y z windy (+ `LiftRange`) jest zachowane na krawędziach, podpory rysują się do wysokości toru (`TrackVisualization.AddSupport` używało stałej wysokości i pozycji 0,0,0 - poprawione). NIE obsługiwane: pochylnie (`HeightOffset`) i wizualna jazda wózka razem z windą (stany dyskretne; przestawienie wymaga, by nikt nie był na ruchomym torze).
- Ruch: `TrolleyTraffic.UpdateSwitches` blokuje też węzły `Transfer` (strefa = długość elementu); wózek czekający przed windą, która nie łączy jego odcinka, NIE blokuje jej (to był zakleszczenie wykryte w symulacji). HMI (SWITCHES, etykiety) i `SetSwitchState` obsługują `Transfer` (przyciski = wyjścia).
- Zmiana założenia (do weryfikacji): numer portu = kolejność od lewej do prawej = numer paska. Dla zwrotnic PRAWYCH oznacza to teraz Q0 = prosta, Q1 = łuk (wcześniej odwrotnie); dla lewych bez zmian, więc `Szyna_poprawiona.xlsm` daje identyczne wyniki (T1 504,475 / T37 14,152 / C41 9,559 / T45 12,449 / T51 13,705 m, barcode 205/0 rozbieżności, trasa 518,627 m).
- Walidacja bez Unity (harness + syntetyczne skoroszyty z `openpyxl`): 2Way, 3Way (SwitchZeroPosIndex 1 = środek), Right Out z In/Out, Curve*InOut (długość 16,927 m zgodna z rachunkiem), Lift (2 poziomy, drugie wejście, różnica wysokości 3 m), Parallel, Rotary (90/-90), Linear, ShuttleLiftRotary; pętla 79,708 m z przesuwnicą i bocznicą: z przełączaniem pozycji co 30 s przez 6 min 8 wózków, 0 kolizji, wózki ruszają po powrocie przesuwnicy. Regresja: `Szyna1.xlsm` i `Szyna_poprawiona.xlsm` bez zmian, symulacja 20 wózków 5 min bez kolizji. Kompilacja Simulation/Tests/Assembly-CSharp (tymczasowe csproj): 0 błędów, 0 ostrzeżeń.
- Testy: `TrackFileReaderTests` - test "unsupported" zamieniony na "unknown element" (`EMS_Gizmo`), dodane: 2Way/3Way, TrackLift, ShuttleLiftRotary (skompilowane, NIE uruchomione w Test Runnerze).
- Ograniczenia/niezweryfikowane: nic z tej partii nie było uruchomione w Unity; układ portów dla zwrotnic prawych i 2Way/3Way oraz reguła auto-prostej to założenia (czekają na prawdziwy układ z windą/prawą zwrotnicą). Tor wielokrawędziowy BEZ pasków kodu ma barcode = mm tylko na krawędzi 0 (stan przejściowy; prawdziwe układy mają paski).

## Aktualizacja (2026-11-28): winda E17 w `szyna_ferrari.xlsm` - przyciski UP/DOWN i animacja

Plik `szyna_ferrari.xlsm` (nowy, nieśledzony w git; jeden arkusz Layoutera) zawiera `EMS_TrackLift` o nazwie **E17** (użytkownik nazywał ją "T17"): `Length` 6305 mm, `LiftRange = -5000` (jedna wartość), ConnPre = T16 (łączone wstecz `I0/Q0`), `RangeVisible = true`. Użytkownik chciał sterowania windą (jedź do góry / do dołu) i animacji opuszczania/podnoszenia. Sterowanie bitami UDP zostaje NA PÓŹNIEJ (użytkownik: "Na razie przyciski góra dół w panelu HMI, potem dodamy do tego kontrolę przez udp"); mapowanie bitów nie zostało ustalone.

Przyczyna "nie mogę sterować E17": `LiftRange` z jedną wartością dawał tylko jedną pozycję (0), więc węzeł `Transfer` miał jedno wyjście i nie było czego przełączać.

Zmiany w kodzie:
- `Track/TrackLayoutReader.cs` (`ClassifyTransfer`): pojedyncza niezerowa wartość `LiftRange` = przejazd od pozycji 0 do tej wartości, czyli dwie pozycje `{0, wartość}` (`lift.Insert(0, 0f)`). Dotyczy tylko windy (nie shuttle/rotary/linear). ZAŁOŻENIE: znaczenie jednej wartości wg konwencji "od zera do wartości", nie sprawdzone w podręczniku LibEMS. Pozycja domyślna = 0 (góra), jeśli brak `LiftZeroPosIndex`.
- `Track/TrackNetwork.cs` (`TrackNode`): `HasVerticalMovement` (węzeł `Transfer` z >=2 wyjściami, te same X/Z i kierunek, różna wysokość Y) oraz `TryGetAdjacentVerticalPosition(kierunek, out pozycja)` (najbliższy wyższy/niższy poziom względem `SelectedOutIndex`).
- `HMI/TrolleyClickProbe.cs` (`DrawSwitchControls`): dla węzłów z `HasVerticalMovement` przyciski `DOWN` i `UP` (wyszarzone, gdy nie ma poziomu w tę stronę) przed zwykłymi przyciskami pozycji; ten sam mechanizm `ApplySwitch` -> `SetSwitchState` -> `RequestOutIndex`, więc zmiana czeka, aż żaden wózek nie jest na windzie (`LOCKED`/`pending`). Zmieniony opis nad sekcją SWITCHES.
- `TrackGenerator/TrackVisualization.cs`: ruchomy odcinek windy jest osobnym obiektem (`Animated lift <nazwa>`, mesh z `BuildLiftPlatformMesh` na długość `ZoneMeters` krawędzi pozycji 0, ten sam materiał szyny) pomijanym w głównym meshu (także podpory w jego strefie). `Update` (tylko Play) animuje `localPosition.y` do wysokości wybranej pozycji: smoothstep, czas `liftAnimationDurationSeconds` = 1,25 s (pole serializowane). Obiekty tworzone w `Rebuild`, niszczone w `DestroyGeneratedAssets` (`hideFlags = DontSave`).
- `Tests/Editor/TrackFileReaderTests.cs`: rozszerzony test `..._TrackLift_ConnectsOnlyTheSelectedLevel` (asercje `HasVerticalMovement`, `TryGetAdjacentVerticalPosition` w obie strony) i nowy `..._TrackLift_SingleRangeValueIsTravelFromZero` (`-3000` -> 2 pozycje, dolna y = -3 m).

Walidacja (w tej sesji WYKONANA, w trybie batch Unity na kopii projektu):
- Testy EditMode: 37 testów, 34 przeszły, 3 nie: `TrolleyMovementTests` (3 testy) - `Scene file not found: Assets/_Project/Scenes/TrackTestScene.unity`. To stara, nieaktualna ścieżka w testach (scena leży w `Scenes/TrackTestScene/TrackTestScene.unity`); niezwiązane ze zmianą, NIE naprawione. Wszystkie 11 testów `TrackFileReaderTests` przeszło, w tym oba testy windy.
- Tymczasowy test (nie zostawiony w repo) wczytał prawdziwy `szyna_ferrari.xlsm`: E17 ma 2 wyjścia (`T16` y=0 oraz `E17.P1` y=-5), `HasVerticalMovement = true`, stan domyślny 0 (góra), z góry tylko DOWN, z dołu tylko UP, `IsMainRouteClosed = true`. E17 nie ma krawędzi wejściowych (wolny początek toru; tor z E17 prowadzi T16 -> C15 -> S14).
- Jak uruchomić testy Unity gdy edytor jest otwarty (blokada projektu): skopiować `Assets`, `Packages`, `ProjectSettings`, `Library` do `C:\Temp\ems_testcopy` (robocopy), ustawić `BEE_CACHE_BEHAVIOUR=None` (bez tego `BeeLocalCacheTool` kończył się "Odmowa dostępu" i błędami kompilacji), uruchomić `Unity.exe -batchmode -nographics -projectPath <kopia> -runTests -testPlatform EditMode -testResults <xml> -logFile <log>` przez `Start-Process` z limitem czasu (jeden przebieg zawiesił się na licencjach; powtórka działała; błąd "Odmowa dostępu" bywał przypadkowy - wtedy powtórzyć bez kasowania `Library/Bee`). Kopię usunięto po testach. `dotnet test` NIE uruchamia testów Unity.

NIEZWERYFIKOWANE w Play/Build (do sprawdzenia przez użytkownika): wygląd przycisków DOWN/UP przy E17, sama animacja, wygląd ruchomego odcinka (brak podpór w strefie windy). Znane ograniczenia: (1) stan logiczny windy przełącza się od razu po zwolnieniu toru, a animacja trwa 1,25 s - w tym czasie wózek mógłby wjechać na jeszcze jadący odcinek (brak blokady na czas animacji); (2) wózek NIE jedzie fizycznie razem z windą, jego wysokość wynika z próbkowania krawędzi; (3) `LiftRange` z wieloma wartościami i inne osie (shuttle/rotary/linear) bez przycisków UP/DOWN - tylko zwykłe przyciski pozycji; (4) sterowanie z UDP (bity góra/dół) jeszcze nie istnieje - `PositionTelegram` nadal wysyła tylko `SelectedOutIndex`/flagi zwrotnic (0=Q0, 1=Q1), dla windy 0 = góra, 1 = dół.

## Stan na koniec sesji (2026-11-28)

Co dziś zrobiono (szczegóły w sekcjach "Aktualizacja (2026-11-28 ...)" poniżej, od najnowszej): windy (UP/DOWN, animacja, przenoszenie wózków między poziomami, kolumna PosOffY), pole ADD zachowuje wpisaną pozycję, okna HMI z przewijaniem, sortowanie listy wózków po ID/POSITION, podgląd szyny myszą (prawy Alt + LPM/PPM), ruch zwrotnic/przesuwnic/obrotnic/liniowych (0,5 s), naprawa spamu w logu (NullReference w `SortHeader`). Plik `Logs/Editor.log` (4,6 GB) został USUNIĘTY po zamknięciu Unity; `Logs/` jest w .gitignore. Zostaje `Logs/assistant-perf.jsonl` (ok. 244 MB, log asystenta Unity AI, nie ruszany).

Stan Git: WSZYSTKO z tej sesji jest niezacommitowane (zmodyfikowane: `TrolleyCameraController`, `TrackSwitchIndicators`, `TrolleyClickProbe`, `TrolleyData`, `TrolleySimulationManager`, `TrolleyTraffic`, `TrolleySuspension`, `TrackLayoutReader`, `TrackNetwork`, `TrackVisualization`, `TrackFileReaderTests`; nowe: `Scripts/AssemblyInfo.cs`, `HMI/TrackPicker.cs`, `Tests/Editor/LiftCarryTests.cs`; nieśledzone skoroszyty `szyna_ferrari.xlsm`, `szyna_kia_door.xlsm`, `szyna_slate.xlsm`, PDF LibEMS; `Szyna1.xlsm` usunięty). Ostatni commit: `8913852`.

Testy: ostatni przebieg w otwartym Unity użytkownika 37/37 (TrackFileReaderTests, LiftCarryTests, PositionTelegramTests, TrackGeometryTests + tymczasowy test wizualizacji, już usunięty). `TrolleyMovementTests` (scena) nie były uruchamiane; 3 z nich padały wcześniej przez złą ścieżkę sceny (`Assets/_Project/Scenes/TrackTestScene.unity`, a scena leży w `Scenes/TrackTestScene/TrackTestScene.unity`) - do poprawki. Jak uruchamiać testy w OTWARTYM Unity (użytkownik nie chce kopii projektu): tymczasowy skrypt w `Assets/_Project/Editor` z `[InitializeOnLoad]` + `TestRunnerApi.Execute` (filtr `groupNames`), wynik do pliku; trzeba na chwilę przenieść fokus na okno Unity (Win32 `SetForegroundWindow`), żeby edytor odświeżył pliki i skompilował; skrypt usunąć po użyciu. Błędy kompilacji widać w `Logs/Editor.log`.

Do zrobienia / niezweryfikowane w Play:
1. Sterowanie windami i zwrotnicami bitami UDP (bity góra/dół, mapowanie niezdecydowane; dziś tylko przyciski w oknie TRACK FILE -> SWITCHES). `PositionTelegram` wysyła tylko `SelectedOutIndex` i flagi (zablokowana, zmiana oczekuje).
2. Obejrzeć w Play: przyciski UP/DOWN, animację wind z wózkiem na platformie, ruch zwrotnic (S89, S93, S97 w `szyna_kia_door.xlsm`), sortowanie listy, podgląd szyny myszą (czy prawy Alt/AltGr jest rozpoznawany), przewijanie okien.
3. Winda nie ma automatu (po starcie wózki czekają na ręczny UP/DOWN); wózki dłuższe niż platforma (np. 7 m na 4 m) blokują windę; przesuwnice/obrotnice z różnym wejściem i wyjściem nie przenoszą wózka; kolumny PosOffX/PosOffZ i RotRel nadal ignorowane.
4. Poprawić ścieżkę sceny w `TrolleyMovementTests`; rozważyć wyłączenie Stack Trace Logging dla Log (Project Settings -> Player), żeby log znów nie urósł.
5. Zacommitować zmiany po przeglądzie (nic nie wypchnięto).

## Aktualizacja (2026-11-28, wieczór): ruch zwrotnic, przesuwnic, obrotnic i torów liniowych

Na życzenie użytkownika (zakres: zwrotnice Left/Right/2Way/3Way (Split i Merge) oraz Parallel/Rotary/Linear; wygląd: przesuw boczny ruchomego odcinka; czas ruchu 0,5 s): zmiana pozycji nie jest już natychmiastowa.
- Logika (`Track/TrackNetwork.cs`, `Movement/TrolleyTraffic.cs`): `TrackNode.SwitchMoveSeconds` = 0,5 s, `IsSwitchMoving/MoveFromIndex/MoveToIndex/MoveProgress`, `IsMoving` (winda lub zwrotnica). Dla węzłów Split i nie-pionowych Transfer: żądanie zaczyna ruch, gdy nikt nie jest na węźle (wózek liczy się jako "na węźle", jeśli dojedzie do niego w czasie ruchu: `Extent + prędkość * 0,5 s`); w trakcie ruchu węzeł jest zablokowany, `ActiveOutEdge`/`TransferTarget` zwracają null (wózki czekają przed nim), a nowa pozycja (`SelectedOutIndex`) obowiązuje po dojechaniu. Dla Merge ruch jest tylko wizualny (logika prawa pierwszeństwa bez zmian). Windy bez zmian (prędkość 2 m/s, przenoszenie wózków).
- Wizualizacja (`TrackGenerator/TrackVisualization.cs`): każda zwrotnica/przesuwnica/obrotnica/liniowa ma ruchomy odcinek (do 1 m, dla Transfer: cała platforma) rysowany osobnym meshem; odpowiadające mu metry szyny w głównym meshu są pomijane (`PlanSwitchPieces`, `pieceStartMeters/pieceEndMeters`). Podczas ruchu środek odcinka jedzie prosto między pozycjami, a kształt wokół środka obraca się między ustawieniami (`PoseSwitchPiece`, `Blend`). Niewybrane odgałęzienie nie ma szyny na długości odcinka (jak język zwrotnicy). Merge: odcinek podąża za wlotem, który ma pierwszeństwo (`MergeTargetInput`), animacja czasowa (0,5 s) niezależna od symulacji.
- Testy (`LiftCarryTests`): `Switch_MovesForHalfASecondAndPassesNobodyWhileMoving`, `Switch_WaitsWhileATrolleyStandsOnIt`. Uruchomione w otwartym Unity użytkownika: 36/36 (TrackFileReaderTests, LiftCarryTests, PositionTelegramTests, TrackGeometryTests); dodatkowo tymczasowy test z refleksją (usunięty) zbudował wizualizację dla `szyna_kia_door.xlsm`: 3 ruchome odcinki (S89, S93, S97), siatki bez NaN, poza w połowie ruchu OK.
- NIEZWERYFIKOWANE w Play: wygląd ruchu (przesuw odcinka w trakcie 0,5 s, szczeliny po niewybranej stronie), zachowanie ruchu Transfer (Parallel/Rotary/Linear) - brak takiego elementu w `szyna_kia_door.xlsm`, sprawdzony tylko kod; obrotnica: kształt odcinka obraca się wokół środka, ale długość odcinka nie jest zachowana idealnie w połowie ruchu. Przesuwnica/obrotnica z różnymi pozycjami wejścia i wyjścia nadal nie przenosi wózka (tylko windy mają przenoszenie).

## Aktualizacja (2026-11-28, wieczór): podgląd szyny myszą (barcode punktu i podświetlenie elementu)

Nowe `HMI/TrackPicker.cs` (dodawany automatycznie przez `TrolleyClickProbe.Awake`, nic nie zmieniono w scenie). Sterowanie (IMGUI, bo asmdef Simulation nie ma referencji do Input System):
- Prawy Alt + lewy klik na szynę: czerwona kropka w klikniętym miejscu i etykieta `BARCODE <wartość> (<element>)` (wartość = `network.FormatBarcode` w tym punkcie, z interpolacją po elemencie).
- Prawy Alt + prawy klik: cały element układu (T, C, S, E... - wszystkie kolejne segmenty o tej samej etykiecie w danej krawędzi) świeci się na żółto (osobny mesh nieco grubszy od szyny, dziecko `TrackVisualization`), a panel na dole pokazuje `ELEMENT <nazwa> barcode <start> - <stop> <długość> m` (zakres pasków kodu elementu z `TrackEdge.TryGetSegmentBarcodeRange`; bez pasków: barcode na początku/końcu elementu).
- Esc czyści kropkę i podświetlenie; klik w puste miejsce czyści odpowiednio kropkę/podświetlenie.
- Prawy Alt rozpoznawany po `KeyCode.RightAlt` (KeyDown/KeyUp), plus zapas: AltGr zgłaszany jako Alt+Control. Kamera (`TrolleyCameraController.UpdateLook`) ignoruje prawy przycisk myszy, gdy trzymany jest prawy Alt, żeby klik nie obracał widoku.
- Wybór punktu: rzutowanie próbek szyny co 0,5 m na ekran, najbliższy odcinek w promieniu 24 px, z interpolacją; platforma windy jest brana z aktualnej wysokości, a pozostałe pozycje windy (bez własnej szyny) nie są wybieralne. Dodane: `TrackVisualization.RailHeightMeters`, `TrackEdge.TryGetSegmentBarcodeRange`.
- Kompilacja w otwartym Unity: OK (jedno ostrzeżenie CS0108 o nazwie metody - poprawione przez zmianę na `DestroyUnityObject`). NIEZWERYFIKOWANE w Play: działanie kliknięć, wygląd kropki/podświetlenia, rozpoznanie prawego Alta na układzie klawiatury użytkownika, podświetlenie elementu na windzie w ruchu (mesh podświetlenia nie podąża za platformą).

## Aktualizacja (2026-11-28, wieczór): spam w Editor.log (4,5 GB) - NullReference w SortHeader

`Logs/Editor.log` urósł w sesji od 9:52 do 4,5 GB (poprzednia sesja 22.11: 0,2 MB). Przyczyna (sprawdzona tylko odczytem logu): ~99% to jeden wyjątek `NullReferenceException` w `TrolleyClickProbe.SortHeader` -> `GUILayout.Button` (null `headerButtonStyle`), rzucany przy każdym evencie GUI okna TROLLEY DIAGNOSTICS. Pierwsze wystąpienie ok. 116 MB od początku logu, tuż po przeładowaniu skryptów w trakcie Play Mode (`domain reloads=1`): stare style przeżyły przeładowanie, a `EnsureStyles` wychodziło wcześnie (`windowStyle != null`), więc nowe style nagłówków zostały null. Poprawka: `EnsureStyles` tworzy style także wtedy, gdy brakuje `headerButtonStyle`/`headerActiveStyle`. Plik logu został usunięty po zamknięciu Unity (patrz "Stan na koniec sesji"). NIEZWERYFIKOWANE w Play (przeładowanie skryptów w trakcie gry).

## Aktualizacja (2026-11-28, wieczór): kolumna PosOffY, windy między poziomami (szyna_kia_door.xlsm)

Plik `szyna_kia_door.xlsm` (nieśledzony w git): tor 1767,8 m, 6 wind `EMS_TrackLift` (E20, E22, E53, E55, E67, E69), `LiftRange = 4000`, `Length` 4000. Kolumna K ("+ PosOffY", mm) = wysokość WEJŚCIA elementu nad wyjściem poprzednika (nie względem zera). Układ: T19 (poziom 0) -> E20 (`PosOffY = -4000`, czyli platforma w pozycji 0 stoi 4 m niżej, a `LiftRange = 4000` podnosi ją do poziomu T19) -> T21 (115 m, poziom -4 m) -> E22 (bez offsetu, stoi na poziomie T21) -> T22_1 (`PosOffY = +4000`, poziom 0). Taka sama para: E53/T54/E55/T56 oraz E67/T68/E69/T70. Wcześniej czytnik ignorował kolumny PosOff*, więc cały tor leżał na jednej wysokości.

Zmiany:
- `Track/TrackLayoutReader.cs`: `LayoutElement.EntryOffsetY` (kolumna `posoffy`, mm -> m); `Place` dodaje offset do wysokości początku elementu (znak zależy od tego, który element deklaruje łącze: `ExplicitLink.Declarer`); tylko oś Y (PosOffX/Z i RotRel nadal ignorowane). Nowe `SnapTransferLinks`: łącze do portu windy leżącego na innym poziomie niż tor jest przepinane na pozycję windy, której port jest na poziomie toru (tolerancja 3 cm) - np. T19 wjeżdża na E20 w pozycji górnej (I1), a T21 odjeżdża z pozycji dolnej (Q0); E22 odwrotnie (wjazd I0, zjazd Q1). `AssignCarry`: winda z jednym torem wejściowym i jednym wyjściowym na RÓŻNYCH pozycjach i pionowym ruchem = "winda przenosząca" (`TrackNode.CarryEntryPosition/CarryExitPosition/IsCarryLift`).
- `Track/TrackNetwork.cs` (`TrackNode`): wysokość platformy `LiftHeightMeters`, ruch `IsLiftMoving/LiftTargetIndex`, `BeginLiftMove/StepLift` (stała prędkość `LiftSpeedMetersPerSecond` = 2 m/s), `PositionHeightMeters(k)`, `HasVerticalMovement` cache'owane; `TransferTarget` zwraca null w czasie ruchu windy; `ForceOutIndex` ustawia platformę od razu. `TrackNetwork.RouteNext`: trasa główna (`MainRoute`, `IsMainRouteClosed`) przechodzi przez windę przenoszącą niezależnie od jej pozycji, więc pętla z tego pliku jest domknięta.
- `Movement/TrolleyTraffic.cs`: `UpdateLift` dla wszystkich wind pionowych: zmiana pozycji to teraz RUCH w czasie symulacji (węzeł zablokowany, stan wybranej pozycji zmienia się dopiero po dojechaniu - znika wcześniejsze ograniczenie "stan logiczny przełącza się od razu, animacja trwa dalej"). Winda przenosząca: wózek, który stoi na platformie wejściowej (środek i tył na platformie, prędkość < 0,05 m/s), nie blokuje windy - jedzie razem z nią (`TrolleyData.IsCarried`, prędkość 0), po dojechaniu zostaje przeniesiony na krawędź pozycji wyjściowej w tym samym miejscu (`Place`). Wózki stojące w kolejce przed windą jej nie blokują, jadący (z uwzględnieniem drogi hamowania) tak. Wózek dłuższy niż platforma (np. 7 m na 4 m) nie zmieści się i zablokuje windę.
- `Movement/TrolleyData.cs`, `Suspension/TrolleySuspension.cs`: `VerticalOffsetMeters` - wózek jedzie wizualnie z platformą (dodawany do pozycji kół).
- `TrackGenerator/TrackVisualization.cs`: platforma windy podąża za `node.LiftHeightMeters` (usunięty własny timer animacji i pole `liftAnimationDurationSeconds`).
- `Scripts/AssemblyInfo.cs`: `InternalsVisibleTo("IndustrialConveyor.Tests")` (testy tworzą `TrolleyData`).
- Testy: `TrackFileReaderTests` (PosOffY obniża tor po windzie; winda między poziomami: wejście u góry, wyjście na dole, trasa T1-T2-T3; prawdziwy `szyna_kia_door.xlsm`: T21 na -4 m, T22_1 na 0, 6 wind przenoszących, trasa domknięta), nowy `LiftCarryTests` (wózek wjeżdża na podniesioną platformę, zjeżdża z nią i odjeżdża dolnym torem; winda nie rusza, dopóki wózek jeszcze wjeżdża; pełna symulacja `szyna_kia_door.xlsm` 20 min z trzema wózkami i prostym operatorem wind: brak nakładania, wózek przechodzi E20 -> T21 -> E22 -> T22_1).

Walidacja: testy uruchomione W OTWARTYM UNITY użytkownika (tymczasowy skrypt edytora wywołujący `TestRunnerApi`, usunięty po użyciu; kolejność: zmiana plików -> fokus okna Unity -> kompilacja -> wynik w pliku): 34/34 (TrackFileReaderTests, LiftCarryTests, PositionTelegramTests, TrackGeometryTests). `TrolleyMovementTests` (scena) nie były uruchamiane - 3 z nich padają od dawna przez złą ścieżkę sceny.

Zachowanie w Play (NIEZWERYFIKOWANE wzrokowo): windy startują w pozycji domyślnej (`LiftZeroPosIndex` pusty = 0): E20/E53/E67 na dole (pozycja wyjściowa), E22/E55/E69 na dole (pozycja wejściowa) - wózki czekają przed E20/E53/E67 aż ktoś kliknie UP (wjazd), potem DOWN, gdy wózek stoi na platformie; E22 i kolejne działają odwrotnie (wjazd z T21 przy pozycji dolnej, potem UP). Sterowanie windą nadal ręczne (przyciski UP/DOWN w oknie TRACK FILE -> SWITCHES) - brak automatu; sterowanie bitami UDP dalej do zrobienia. W logu Unity `Logs/Editor.log` ma 4,8 GB (spam stack trace'ów Debug.Log z `ToggleDiagnostics` itp.) - warto ustawić Stack Trace Logging na None dla Log albo wyczyścić plik.

## Aktualizacja (2026-11-28, później): sortowanie listy zawieszek po ID i POSITION

Okno TROLLEY DIAGNOSTICS (`HMI/TrolleyClickProbe.cs`): nagłówki `ID` i `POSITION (barcode)` są klikalne. Klik = sortowanie rosnące (ID numerycznie wg cyfr z `T-001`; POSITION wg barcode, zawieszki bez barcode (-1) na końcu, remis rozstrzyga ID). Aktywny nagłówek jest zielony z `^`; ponowny klik w ten sam nagłówek wyłącza sortowanie (kolejność jak w symulacji, `TrolleySortMode.None`). Sortowanie jest ciągłe: kolejność liczona jest co klatkę (`UpdateDisplayOrder`, tylko na evencie Layout, żeby Layout i Repaint widziały te same wiersze), więc zawieszka, która zrobi okrążenie i zmieni barcode, sama przeskakuje na właściwe miejsce. Gdy fokus jest w polu tekstowym wiersza (`MOVE TO` lub `TARGET`, nazwa kontrolki `TrolleyRowField`), kolejność jest zamrożona, żeby wpisywany tekst nie przeskoczył do pola innej zawieszki; po wyjściu z pola odświeża się dalej. Nowe/usunięte zawieszki są uwzględniane także w trakcie zamrożenia. Kompilacja Unity (batch na kopii) OK, testy EditMode bez zmian (34/37, te same 3 stare błędy ścieżki sceny). NIEZWERYFIKOWANE w Play (zachowanie IMGUI: klik w nagłówek, ciągłe przeskakiwanie, zamrożenie podczas edycji, brak błędów layoutu w Console).

## Aktualizacja (2026-11-28, później): okna HMI uciete / brak paska przewijania

Objaw: okno TROLLEY DIAGNOSTICS miało dolną część listy zawieszek poza oknem (ostatnie wiersze niewidoczne, dół paska przewijania ucięty). Przyczyna (`HMI/TrolleyClickProbe.cs`): lista miała stałą wysokość `windowRect.height - 176`, a nad nią są elementy o zmiennej wysokości (zawijany komunikat błędu/sukcesu, zawijany nagłówek ADD TROLLEY), więc suma przekraczała wysokość okna. Okna TRACK FILE i UDP CONFIG nie miały przewijania w ogóle (długa sekcja SWITCHES / komunikaty błędów mogły wychodzić poza okno).
Poprawka: lista wózków używa `GUILayout.ExpandHeight(true)` (zajmuje dokładnie resztę okna); zawartość okien TRACK FILE i UDP CONFIG pod nagłówkiem jest w przewijanym widoku `ExpandHeight` (stan przewijania w `windowScroll`, `GetWindowScroll`). Kompilacja Unity (batch na kopii) OK, testy EditMode jak wyżej (34/37, te same 3 stare błędy ścieżki sceny). NIEZWERYFIKOWANE wizualnie w Play (układ IMGUI nie był oglądany); do sprawdzenia przy różnych rozmiarach Game View. Uwaga: okno diagnostyczne ma rect przeliczany co klatkę, więc nie da się go przeciągnąć (stan sprzed zmiany, nie ruszane).

## Aktualizacja (2026-11-28, później): pole POSITION (barcode) przy ADD TROLLEY zachowuje wpisaną wartość

Objaw: po wpisaniu pozycji (np. 15000) i ADD zawieszka wskakiwała w to miejsce, ale pole wracało do "sugerowanej" wartości (np. 299151 - wolne miejsce na końcu toru). Przyczyna: `TrolleyClickProbe.AddSelectedTrolley` wywoływał po dodaniu `RefreshSuggestedPosition`, a `DrawAddControls` odświeżał sugestię także przy pustym polu i przy każdej zmianie typu wózka.
Poprawka (`HMI/TrolleyClickProbe.cs`): sugestia wpisywana jest tylko raz, przy pierwszym narysowaniu pola (`addPositionInitialized`); po ADD, po zmianie typu i po wyczyszczeniu pola wpisana wartość zostaje. Skutek uboczny (zamierzony): kolejne ADD na tę samą pozycję zgłosi "Trolley spacing overlaps ..." - pole trzeba zmienić ręcznie. Kompilacja Unity (batch na kopii) OK, testy EditMode jak wyżej (34/37, te same 3 stare błędy ścieżki sceny). NIEZWERYFIKOWANE w Play.

## Aktualizacja (2026-11-29): okno INTERFACE - podgląd danych PLC każdej zawieszki (TYLKO PODGLĄD)

Źródło: `Dla_glupka_interfejs.xlsx` (arkusz `PLC Tags`, katalog projektu): dwa obrazy procesu po 80 B na zawieszkę. `UDT_small_ems>master` (EMS1>Master, wejścia `%I0.0`-`%IB79`, 47 tagów) i `UDT_small_master>ems` (Master>EMS1, wyjścia `%Q0.0`-`%QB79`, 48 tagów); ostatnie 30 B każdego obrazu to `DataFrameArray` (ramka danych z licznikami paczek `I1179`/`I1180` i potwierdzeniem `S1177_DataReceived`). Użytkownik poprosił: najpierw samo okno podglądu dla każdej zawieszki, BEZ użycia do ruchu i do czegokolwiek - podpięcie do obsługi ruchu dopiero po jego wyraźnej zgodzie.

Nowe pliki:
- `Scripts/Communication/InterfaceTag.cs`: `InterfaceTagType`, `InterfaceTag` (nazwa, typ, offset, bit, adres `%I/%Q`, dekodowanie Bool/Byte/Word/Int/DInt/Real/Bytes). ZAŁOŻENIE (do potwierdzenia): kolejność bajtów Siemens, czyli big-endian (adresy `%ID/%IW/%QD` z TIA Portal); `Real` = IEEE754 big-endian.
- `Scripts/Communication/TrolleyInterfaceLayout.cs`: tabela tagów wygenerowana z Excela (`EmsToMaster`, `MasterToEms`, `ImageSizeBytes = 80`). Elementy `DataFrameArray[n]` są w jednym tagu `Bytes` (30 B), nie osobno.
- `Scripts/Communication/TrolleyInterfaceData.cs`: dwa `byte[80]` na zawieszkę (`EmsToMaster`, `MasterToEms`), na razie zawsze zerowe - nic ich nie wypełnia.
- `Scripts/HMI/TrolleyInterfaceWindow.cs`: okno IMGUI (przycisk `INTERFACE [+]` w prawym górnym rogu, na lewo od `TRACK FILE`, `Screen.width - 792`; okno przeciągane, ID okna 638217). Wybór zawieszki przyciskami ID (zapamiętany po ID), dwie kolumny (EMS1>Master / Master>EMS1) z nazwą, typem, adresem i wartością; Bool: 1 zielone, 0 szare; `SHOW SPARE` pokazuje rezerwy (domyślnie ukryte). `EnsureStyles` sprawdza WSZYSTKIE style na null (nauczka ze `SortHeader`). Dodawane automatycznie w `TrolleyClickProbe.Awake` (nic nie zmieniono w scenie).
- `Tests/Editor/TrolleyInterfaceLayoutTests.cs`: pokrycie obrazu bez nakładania, dekodowanie big-endian i adresy.
Zmienione: `Movement/TrolleyData.cs` (nowa właściwość `Interface`, tylko dane, bez wpływu na ruch), `HMI/TrolleyClickProbe.cs` (jedna linia w `Awake` dodająca okno).

Walidacja WYKONANA bez Unity: tymczasowy `dotnet build` kopii csproj (Simulation + Tests z nowymi plikami): 0 błędów, 0 ostrzeżeń; mały program konsolowy z trzema plikami `Communication` porównany z Excelem: 95 tagów, nazwy/typy/adresy IDENTYCZNE; dekodowanie `3F C0 00 00` = 1,5, `FF FF FF FE` = -2, bit 46.2 = 1. Tymczasowe pliki usunięte.
NIEZWERYFIKOWANE: kompilacja w otwartym Unity (po zmianie plików `Library/ScriptAssemblies` miało jeszcze stare timestampy z 28.11 - Unity nie przeładowało skryptów mimo przeniesienia fokusu; trzeba kliknąć okno Unity), wygląd i układ okna w Play, testy EditMode `TrolleyInterfaceLayoutTests` (nie uruchomione). Wartości w oknie są na razie wszystkie zerowe.
Następny krok (dopiero po zgodzie użytkownika): ustalić, co wypełnia obrazy (np. prędkość/pozycja z symulacji do `EmsToMaster`) i co czyta `MasterToEms`.

## Aktualizacja (2026-11-29, później): okno INTERFACE - pierwsze statusy z symulacji (R1002_ActValSpeed, I1004_ActPos)

Na życzenie użytkownika (zaznaczone na zrzucie dwa pierwsze tagi EMS1>Master) obraz EmsToMaster każdej zawieszki jest wypełniany z symulacji, WYŁĄCZNIE do podglądu - nic go nie czyta, ruch bez zmian.
- `R1002_ActValSpeed` (Real) = `TrolleyData.ActualSpeedMetersPerSecond` x 1000, czyli mm/s (jak kolumna ACTUAL mm/s). ZAŁOŻENIE jednostki - do potwierdzenia.
- `I1004_ActPos` (DInt) = `TrolleySimulationManager.GetBarcode(trolley)` w mm (to samo co kolumna POSITION (barcode); -1 = brak paska kodu). ZAŁOŻENIE: pozycja = barcode, nie metry po krawędzi - do potwierdzenia.
- Nowe: `Scripts/Communication/TrolleyInterfaceStatus.cs` (komponent na obiekcie managera, `Update` co klatkę, dodawany w `TrolleyClickProbe.Awake`); `InterfaceTag.WriteReal/WriteDInt` (big-endian, kontrola typu), `TrolleyInterfaceLayout.FindTag`; test round-trip w `TrolleyInterfaceLayoutTests`. Pozostałe tagi nadal zerowe.
- Walidacja: tymczasowy `dotnet build` Simulation + Tests: 0 błędów (ostrzeżenia CS2002 tylko od mojego tymczasowego csproj, bo Unity już dopisało wcześniejsze pliki). Unity przekompilowało wcześniejsze pliki okna o 14:05 (powstały `.meta`), ale `TrolleyInterfaceStatus.cs` jeszcze NIE zostało podjęte (brak `.meta`, trzeba kliknąć okno Unity). NIEZWERYFIKOWANE: działanie w Play (wartości w oknie), testy EditMode (w tym nowy round-trip).

## Aktualizacja (2026-11-29, później): okno INTERFACE - przyciski zawieszek posortowane rosnąco

Przyciski wyboru zawieszki w `HMI/TrolleyInterfaceWindow.cs` są sortowane automatycznie rosnąco po numerze z ID (`T-001` ... `T-014`), a nie w kolejności symulacji. Kolejność liczona na evencie Layout (jak w sortowaniu listy diagnostycznej), więc nowe/usunięte zawieszki i zmiana ID układają się same. Walidacja: tymczasowy `dotnet build` Simulation 0 błędów, 0 ostrzeżeń; Unity przekompilowało skrypty o 14:21 (przed tą zmianą). NIEZWERYFIKOWANE w Play.

## Aktualizacja (2026-11-29, później): sterowanie zawieszką z okna INTERFACE (Master>EMS1)

Użytkownik zezwolił na podpięcie do ruchu. Zakres (dokładnie to, co zlecił): `R1201_MaxSpeed` = prędkość szybka, `R1200_MinSpeed` = prędkość wolna (dojazd), `I1023_DestPos` = cel, `I1257_LimSwSWFwd` = limit nadmiarowy: gdy `LimSwSWFwd < DestPos` zawieszka nie jedzie. NIE używane jeszcze (nie zlecone): `I1013_SetRamp`, `I1258_LimSwSWRev`, `I1204_SlApprDist`, reszta tagów.
- Jednostki (ZAŁOŻENIA): prędkości w mm/s (Real), pozycje = barcode w mm (jak `I1004_ActPos` i kolumna POSITION). `DestPos` to barcode pod czytnikiem zawieszki.
- Okno INTERFACE: kolumna Master>EMS1 jest edytowalna (liczby wpisuje się, bity przełącza kliknięciem; wartość zapisuje się na bieżąco, gdy tekst jest poprawny; Bytes tylko odczyt), EMS1>Master tylko odczyt. Nowy przełącznik `DRIVE T-xxx FROM INTERFACE` (per zawieszka, DOMYŚLNIE WYŁĄCZONY, żeby zerowe tagi nie zatrzymały całej symulacji) i linia statusu (`OFF`, `HOLD: ...`, `NO TARGET`, `NO ROUTE`, `MOVING: x m to go`, `ARRIVED`).
- Logika: `Movement/TrolleyInterfaceController.cs` (wołany w `TrolleySimulationManager.AdvanceSimulation` przed `traffic.Step` tylko dla zawieszek z włączonym sterowaniem; ustawia `TargetSpeedMetersPerSecond`, więc odstępy, zwrotnice, windy i awaryjne stopy z `TrolleyTraffic` nadal działają). Cel: barcode -> środek zawieszki (z offsetem czytnika) -> dystans w przód po aktywnej trasie (`TrackNetwork.TryGetDistanceAhead`, nowa metoda, respektuje stany zwrotnic). Profil: prędkość szybka, hamowanie do wolnej (z 0,9 x opóźnienia typu), wolna na dojeździe, zatrzymanie na celu (tolerancja 10 mm). Cel poza aktywną trasą = `NO ROUTE` i zawieszka stoi (ręcznie ustaw zwrotnice). Wyłączenie sterowania zostawia ostatnią prędkość zadaną; pole TARGET w panelu jest nadpisywane, gdy sterowanie jest włączone.
- Nowe pliki/zmiany: `InterfaceTag` (zapis: `WriteReal/WriteDInt/WriteBool/TryWriteInteger/TryWriteText`), `TrolleyInterfaceData` (`ControlEnabled`, `ControlStatus`, cache celu), `Tests/Editor/TrolleyInterfaceControlTests.cs`.
- Walidacja WYKONANA w otwartym Unity (tymczasowy skrypt z `TestRunnerApi`, usunięty): testy interfejsu 8/8 (w tym zawieszka na prostym torze jedzie do barcode 30000 i staje w +-25 mm, nie przekracza MaxSpeed, nie rusza przy `LimSwSWFwd < DestPos`, bez wpływu przy wyłączonym sterowaniu); wszystkie testy EditMode: 50 przeszło, 3 padły (znane: `TrolleyMovementTests` - zła ścieżka sceny `Assets/_Project/Scenes/TrackTestScene.unity`, niezwiązane). NIEZWERYFIKOWANE w Play: wygląd edytowalnych pól (IMGUI, fokus), jazda na prawdziwym torze ze zwrotnicami/windami i skokami barcode, zachowanie przy `NO ROUTE`.

## Aktualizacja (2026-11-29, wieczór): LimSwSWRev, SlApprDist i SetRamp w sterowaniu z interfejsu

- `I1258_LimSwSWRev` (dolny limit): zawieszka nie jedzie, gdy `DestPos < LimSwSWRev` (status `HOLD: LimSwSWRev > DestPos`); symetrycznie do `LimSwSWFwd`. Domyślne 0 nie blokuje.
- `I1204_SlApprDist` (mm): odległość przed celem, od której zawieszka jedzie wolną prędkością (`MinSpeed`). Zawieszka ma być już wolna w tej odległości.
- `I1013_SetRamp` (ms): czas hamowania z prędkości szybkiej do wolnej, stałe opóźnienie (fast - slow) / ramp; hamowanie zaczyna się tyle wcześniej, by wolna prędkość była osiągnięta w `SlApprDist` (droga hamowania = (fast+slow)/2 x ramp). `SetRamp = 0` = zwykłe opóźnienie typu zawieszki. Ostatnie zatrzymanie na celu (z wolnej do 0) zawsze zwykłym opóźnieniem typu. Bez prędkości wolnej (`MinSpeed = 0`) hamuje z rampą prosto do zatrzymania na celu.
- Rampa bywa ostrzejsza niż opóźnienie napędu (typ 3 m: 0,5 m/s^2; 1500 ms z 1,5 do 0,3 m/s to 0,8 m/s^2). Dlatego `TrolleyData.BrakingBoostMetersPerSecondSquared` (ustawiane tylko w fazie hamowania z szybkiej do wolnej) podnosi opóźnienie napędu w `TrolleyTraffic` (`Max(opóźnienie typu, boost)`); obliczenia bezpiecznych odstępów nadal używają opóźnienia typu.
- Status w oknie: `MOVING (fast|braking|slow|stopping): x m to go`.
- Kod: `Movement/TrolleyInterfaceController.cs` (`CalculateTargetSpeed` ma nową sygnaturę), `TrolleyData`, `TrolleyTraffic` (jedna linia), `HMI/TrolleyInterfaceWindow.cs` (opis), testy `TrolleyInterfaceControlTests`.
- Walidacja: `dotnet build` Simulation + Tests 0 błędów. Przebieg w otwartym Unity przed poprawką testu rampy: 52 przeszło, 4 padły: 3 znane (zła ścieżka sceny w `TrolleyMovementTests`) i test rampy (błąd w samym teście: wykrywał początek hamowania w czasie rozpędzania; test poprawiony). PO poprawce testów NIE uruchomiono ponownie (Unity nie przeładowało skryptów, prawdopodobnie Play Mode) - do ponownego uruchomienia w Test Runnerze: `TrolleyInterfaceControlTests`. NIEZWERYFIKOWANE w Play.

## Aktualizacja (2026-11-29, 16:15): SetRamp ustawia też przyspieszenie

Zgłoszenie użytkownika: `SetRamp = 500` rozpędzało zawieszkę przez 5 s. Przyczyna: rampa dotyczyła tylko hamowania z szybkiej do wolnej, a rozpędzanie szło z przyspieszeniem typu (3 m: 0,3 m/s^2 = 5 s do 1,5 m/s). Poprawka: gdy `SetRamp > 0`, przyspieszenie = MaxSpeed / SetRamp (0 -> MaxSpeed w czasie SetRamp), przez `TrolleyData.AccelerationOverrideMetersPerSecondSquared` użyte w `TrolleyTraffic` zamiast przyspieszenia typu (może być i większe, i mniejsze). Hamowanie z szybkiej do wolnej bez zmian (fast->slow w SetRamp). `SetRamp = 0` = parametry typu. Nowy test `Trolley_AcceleratesToTheFastSpeedWithinTheRampTime` (0,5 s +-0,15). `dotnet build` 0 błędów; testów w Unity NIE uruchomiono (Unity nie przeładowało skryptów, prawdopodobnie Play Mode); do uruchomienia w Test Runnerze `TrolleyInterfaceControlTests`.

## PLAN NA JUTRO (ustalony 2026-11-29, wieczorem): wyłączyć automatyczną jazdę z interfejsu, jazda do tyłu odpada

Decyzja użytkownika (dosłownie): "Pierdol to. Pamiętaj że to ja steruję targetem. Jeżeli dam target który spowoduje wyjechanie z toru to jest moja wina i moja sprawa. Ty masz przestać sterować kinematyką. Wyłącz tryb automatycznej jazdy. Ja nadaję targety." oraz "zrób to dopiero jutro; dzisiaj zapisz tylko ten plan". DZISIAJ NIC NIE ZMIENIANO W KODZIE.

Co z tego wynika:
1. Jazda do tyłu (pełna, przez zwrotnice i windy - wariant B wybrany chwilę wcześniej) jest ANULOWANA. Nic z niej nie zaczęto w kodzie (tylko analiza `TrolleyTraffic`/`TrackNetwork`, nic nie zapisano). Powód: użytkownik sam podaje targety i odpowiada za targety poza torem; symulacja ma nie planować trasy ani kierunku.
2. Do wyłączenia/usunięcia jutro (automatyczna jazda do `DestPos`): `Movement/TrolleyInterfaceController.cs` (profil prędkości, `CalculateTargetSpeed`, `Apply` wołane w `TrolleySimulationManager.AdvanceSimulation` przed `traffic.Step`), przełącznik `DRIVE T-xxx FROM INTERFACE` i linia statusu w `HMI/TrolleyInterfaceWindow.cs`, `TrolleyInterfaceData.ControlEnabled/ControlStatus` i cache celu, `TrackNetwork.TryGetDistanceAhead`, `TrolleyData.BrakingBoostMetersPerSecondSquared` i `AccelerationOverrideMetersPerSecondSquared` oraz ich użycie w `TrolleyTraffic` (dwie linie przy `AdvanceSpeed`), testy `TrolleyInterfaceControlTests`. Stan na dziś: sterowanie jest domyślnie WYŁĄCZONE (przełącznik per zawieszka), więc bez zaznaczenia nic nie jedzie samo.
3. Zostaje: okno INTERFACE jako podgląd/edycja obrazów PLC (`Master>EMS1` edytowalne, `EMS1>Master` odczyt), statusy `R1002_ActValSpeed` i `I1004_ActPos` (`TrolleyInterfaceStatus`), tabela tagów z Excela, sortowanie przycisków po ID, testy `TrolleyInterfaceLayoutTests`.

DO USTALENIA NA POCZĄTKU JUTRZEJSZEJ SESJI (nie zgadywać):
- Co dokładnie znaczy "przestań sterować kinematyką": czy zawieszkę nadal porusza zadana prędkość (pole TARGET w panelu / tag z interfejsu) i tylko usuwamy planowanie dojazdu do `DestPos` (profil, hamowanie, SlApprDist, SetRamp, limity), czy cała kinematyka ma przyjść z zewnątrz (np. po UDP z PLC), a symulacja tylko ją wykonuje?
- Skąd symulacja ma brać "targety" po wyłączeniu automatyki (tagi `Master>EMS1`, UDP, panel) i które tagi mają coś robić (np. samo `R1201_MaxSpeed` jako prędkość zadana)?
- Co z `SetRamp` (przyspieszenie/hamowanie) i limitami `LimSwSWFwd/Rev` - usunąć razem z automatem czy zostawić jako osobne, proste ograniczenia?
Po odpowiedzi: usunąć/wyłączyć wymienione elementy, uruchomić testy EditMode w Unity (pamiętać: Unity przeładowuje skrypty dopiero poza Play Mode), dopisać wynik tutaj.

## Aktualizacja (2026-12-03): JAZDA DO TYŁU włączona (plan "wyłączyć automat" z 2026-11-29 ANULOWANY)

Użytkownik cofnął decyzję o wyłączeniu sterowania kinematyką: automat z interfejsu zostaje, dodano jazdę do tyłu - pełną (przez zwrotnice i windy, wariant B), na tych samych tagach co do przodu. Sekcja "PLAN NA JUTRO" wyżej jest nieaktualna.
- Prędkość ze znakiem: `ActualSpeedMetersPerSecond` i `TargetSpeedMetersPerSecond` ujemne = jazda do tyłu (UDP i `R1002_ActValSpeed` niosą znak). `SetTargetSpeed` przyjmuje ujemne (ogranicza do +-max), pole TARGET mm/s w panelu przyjmuje ujemne (RĘCZNIE: wpisz np. -1000). `TrolleyDriveModel.AdvanceSignedSpeed` (nowa; stare `AdvanceSpeed` bez zmian): przyspieszanie w bieżącym kierunku = przyspieszenie, hamowanie/zatrzymanie/odwrócenie przez zero = opóźnienie.
- `TrolleyTraffic`: cofanie `MoveBack` po śladzie zawieszki (`Trail`), potem po krawędzi zwykle poprzedzającej (`PreviousEdge`; przez zwrotnice, windy i scalenia wchodzi na krawędź, z której przyjechała); `FindBehind` (zawieszka z tyłu i początek toru: staje korpusem na początku toru, jak przód na końcu toru); ograniczenie prędkości i `EnforceSpacing` w obie strony (podwójna kontrola odstępu przy cofaniu); sprawdzenia "stoi/rusza" używają `Abs` prędkości (zamki zwrotnic i wind, `IsAboardAndStopped`, `IsIdle`). Zawieszka jadąca do przodu traktuje cofającą się zawieszkę przed sobą jak stojącą (konserwatywnie). Zachowanie przy prędkościach >= 0 bez zmian.
- Automat (`TrolleyInterfaceController`): wybiera KRÓTSZĄ drogę do celu: do przodu po aktywnej trasie (`TryGetDistanceAhead`) albo do tyłu po śladzie (`TrackNetwork.TryGetDistanceBehind`, nowa); remis = do przodu; status `MOVING REVERSE (...)`; `NO ROUTE` tylko gdy celu nie ma ani z przodu, ani z tyłu. Profil (fast/slow/SlApprDist/SetRamp/limity) ten sam w obu kierunkach.
- Nowe testy (`TrolleyInterfaceControlTests`): cofanie z ujemną prędkością i stop na początku toru, odstęp od zawieszki z tyłu przy cofaniu, cofanie z platformy windy na tor wejściowy, automat dojeżdżający do celu za zawieszką. Zmieniono: `TrolleySimulationManager` (`SetTargetSpeed`, stan operacyjny z `Abs`), `TrackSwitchIndicators` (stan "stoi" z `Abs`).
- Walidacja WYKONANA w otwartym Unity (tymczasowy runner, usunięty): wszystkie testy EditMode 58 przeszło, 3 padają (znane: `TrolleyMovementTests` - zła ścieżka sceny). NIEZWERYFIKOWANE w Play: wygląd/zachowanie cofania na prawdziwym torze (zwrotnice, windy z wózkiem, scalenia).
- Znane ograniczenia: cofanie ignoruje reguły pierwszeństwa na scaleniach (cofająca się zawieszka w strefie scalenia nie jest brana pod uwagę przez token) i wraca po śladzie (do 4 ostatnich krawędzi, potem krawędzią domyślną - przy scaleniu może to być inna niż ta, z której przyjechała); cofanie PRZEZ windę w ruchu/zablokowaną jak przód (czeka); tylne koło/wizualizacja przy cofaniu korzysta ze skróconego śladu. Pozycja końcowa przy ruchu do tyłu liczona tym samym barcode z czytnikiem z przodu zawieszki (czytnik zawsze z przodu, niezależnie od kierunku jazdy).