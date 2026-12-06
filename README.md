# Generator przypadków testowych na podstawie grafu przepływu sterowania

Celem projektu jest analiza kodu źródłowego wybranej metody C#, zbudowanie jej grafu przepływu sterowania (CFG) i automatyczne wygenerowanie gotowych przypadków testowych. Generator ma dobrać argumenty tak, aby testy pokryły możliwie wszystkie krawędzie grafu.

Głównym kryterium porównywnawczym będzie osiągnięte pokrycie i liczba wygenerowanych przypadków ze złożonością cyklomatyczną McCabe’a.

## Założenia

- Generator odczytuje składnię i typy danych analizowanej metody za pomocą Roslyn, buduje graf tej metody i sam dobiera wartości argumentów.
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

Aplikacja wczytuje plik `.cs` i pozwala wybrać metodę do analizy. Kompilator Roslyn rozpoznaje typy i symbole w kodzie, a aplikacja sprawdza, czy sygnatura i ciało wybranej metody mieszczą się w zakresie przyjętym w założeniach projektu. Przy nieobsługiwanej konstrukcji wskazuje jej miejsce w kodzie.

Aplikacja buduje graf przepływu sterowania (CFG) wybranej metody. Dla prostych metod działa już automatyczny dobór argumentów i pomiar pokrycia krawędzi. Trwają prace nad rozszerzeniem tych funkcji.

## Uruchomienie

Wymagane .NET 10 SDK.

```sh
git clone https://github.com/TexablePlum/CFG_Test_Generator.git
cd CFG_Test_Generator
dotnet run --project CfgTestGenerator/CfgTestGenerator.csproj
```

## Dokumentacja

[Otwórz skompilowaną dokumentację (PDF)](https://texableplum.github.io/CFG_Test_Generator/documentation.pdf)

Źródło dokumentacji znajduje się w [docs/main.tex](docs/main.tex).
