# Generator przypadków testowych na podstawie grafu przepływu sterowania

Celem projektu jest analiza kodu źródłowego wybranej metody C#, zbudowanie jej grafu przepływu sterowania (CFG) i automatyczne wygenerowanie gotowych przypadków testowych. Generator ma dobrać argumenty tak, aby testy pokryły możliwie wszystkie krawędzie grafu.

Głównym kryterium porównywnawczym będzie osiągnięte pokrycie i liczba wygenerowanych przypadków ze złożonością cyklomatyczną McCabe’a.

## Założenia

- Generator odczytuje składnię i typy danych analizowanej metody za pomocą kompilatora Roslyn, buduje graf tej metody i sam dobiera wartości argumentów.
- Wynikiem są uruchamialne testy regresyjne w xUnit. Każdy test wywołuje metodę z konkretnymi argumentami i sprawdza zaobserwowaną wartość zwrotną lub typ wyjątku.
- Raport pokazuje liczbę testów, pokryte krawędzie grafu oraz złożoność cyklomatyczną metody.

## Planowany zakres i ograniczenia

- Analiza dotyczy metod statycznych, których wynik zależy wyłącznie od argumentów.
- Planowane typy parametrów i wyniku to: `int`, `long`, `float`, `double` oraz `bool`.
- Wywołania innych metod, dostęp do pól, parametry przekazywane przez referencję, tablice, kolekcje i przetwarzanie tekstu nie są obecnie rozpatrywane. 
- Dla nieobsługiwanej konstrukcji analizator ma wskazać jej położenie w kodzie.
- Jawny `throw` kończy ścieżkę wyjątkiem. Wygenerowany test sprawdza jego typ. Obsługa wyjątków wewnątrz metody (`try/catch/finally`) nie jest planowana.
- W warunkach złożonych graf uwzględnia nawiasy, negację (`!`) i kolejność sprawdzania warunków. Dla `a && b` program sprawdza `b` tylko wtedy, gdy `a` jest prawdziwe, a dla `a || b` tylko wtedy, gdy `a` jest fałszywe.

## Status

Aplikacja wczytuje i waliduje wybraną metodę C#, buduje jej graf przepływu sterowania (CFG) i automatycznie dobiera argumenty zwiększające pokrycie krawędzi. Wygenerowane przypadki można wyeksportować do osobnego projektu xUnit.

Raport pokazuje liczbę wygenerowanych przypadków, pokrycie krawędzi i złożoność cyklomatyczną McCabe’a.

## Uruchomienie

Wymagane .NET 10 SDK.

```sh
git clone https://github.com/TexablePlum/CFG_Test_Generator.git
cd CFG_Test_Generator
```

### Interfejs CLI

```text
dotnet run --project CfgTestGenerator/CfgTestGenerator.csproj -- <plik.cs> [tryb]
```

Separator `--` oddziela opcje `dotnet run` od argumentów generatora. Pierwszym argumentem generatora jest ścieżka do pliku C#. Jeśli zawiera kilka deklaracji metod, wybierz numer z listy w konsoli. Jeśli w pliku występuje tylko jedna metoda jest wybierana automatycznie.

| Argumenty po `<plik.cs>` | Działanie |
| --- | --- |
| Brak | Waliduje wybraną metodę, buduje CFG i wypisuje liczbę węzłów i krawędzi oraz złożoność McCabe’a. |
| `<zestaw> [<zestaw> ...]` | Śledzi przebieg metody dla podanych argumentów. Wypisuje wynik lub typ wyjątku, odwiedzone krawędzie oraz łączne pokrycie. |
| `--auto` | Automatycznie dobiera zestawy argumentów zwiększające pokrycie krawędzi i wypisuje przebiegi oraz raport pokrycia dla każdej wybranej metody. |
| `--export <framework> <katalog-wyjściowy>` | Automatycznie dobiera przypadki i zapisuje je w nowym lub istniejącym projekcie testowym generatora. Aktualnie dostępny framework to `xunit`. Katalog wyjściowy jest katalogiem nadrzędnym projektu. |
| `--xunit <katalog-wyjściowy>` | Skrót dla `--export xunit <katalog-wyjściowy>`. |

W trybach `--auto`, `--export` i `--xunit` możesz wskazać konkretne metody podając ich numery np. `1,3,4`, albo wpisać `all`, żeby wybrać wszystkie metody. Generator raportuje błędy poszczególnych metod i kontynuuje dla pozostałych.

W trybie ręcznym każdy zestaw argumentów odpowiada jednemu przebiegowi metody. Podaj wartości w kolejności parametrów i oddziel je przecinkami. Kolejne zestawy oddziel spacją. Liczby ułamkowe zapisuj z kropką, a wartości logiczne jako `true` lub `false`.

Poprawne wykonanie zwraca kod `0`, również przy częściowym pokryciu. Obsłużony błąd zwraca kod `1` i wypisuje komunikat na standardowe wyjście błędów.

### Przykład eksportu

```sh
dotnet run --project CfgTestGenerator/CfgTestGenerator.csproj -- examples/Examples.cs --xunit TestResults/Examples
```

Wpisz `1,2,4`, żeby wyeksportować oba przeciążenia `Sign` i metodę `AreBothPositive`, a następnie uruchom projekt xUnit.

```sh
dotnet test TestResults/Examples/CfgGeneratedTests/CfgGeneratedTests.csproj
```

Każda metoda i każde przeciążenie ma osobny plik `CfgTests_<metoda>_<identyfikator>.cs`. Podając ten sam katalog wyjściowy w kolejnych uruchomieniach, dopiszesz kolejne metody do projektu `CfgGeneratedTests`. Dotychczasowe pliki testów zachowują swoją zawartość. Metody mogą pochodzić z różnych plików źródłowych, jeśli pliki dają się skompilować razem.

### Testy projektu

Testy samego generatora uruchomisz z katalogu głównego repozytorium.

```sh
dotnet test CfgTestGenerator.slnx
```

## Dokumentacja

[Otwórz skompilowaną dokumentację (PDF)](https://texableplum.github.io/CFG_Test_Generator/documentation.pdf)

Źródło dokumentacji znajduje się w [docs/main.tex](docs/main.tex).
