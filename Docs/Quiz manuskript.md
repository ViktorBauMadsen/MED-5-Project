# Slut-quiz — manuskript

Fem lette sandt/falsk-spørgsmål efter sidste rum. Formålet er at se, om spillerne har lært noget om genstandene
undervejs. Spilleren hører først spørgsmålet (`slutning`) og derefter **én** påstand, som er optaget i to udgaver:
en sand (`rigtig`) og en falsk (`forkert`). Så siger spilleren, om påstanden var sandt eller falsk.

**Knapper:** øverste knap bagpå på **højre** controller = **sandt**, på **venstre** controller = **falsk**
(kan byttes med `trueHand` på EndQuiz). Sideknap (begge) = hør det igen.

**Filer** i `Assets/Audio/Narration/Final Quiz` (kør **MED5 > Set Up End Quiz** og gem scenen, når I ændrer dem):

| Fil | Bruges til |
|---|---|
| `Intro til sidste spørgerunde` | Intro før første spørgsmål |
| `<genstand>/Sidste spørgsmål slutning…` | Spørgsmålet (spilles først) |
| `<genstand>/Sidste spørgsmål rigtig…` | Den sande påstand |
| `<genstand>/Sidste spørgsmål forkert…` | Den falske påstand |
| `Outro` | Efter sidste svar |

Mapper: `Uroksen`, `Hvalfanger`, `Egtvedpigen`, `Guldhornene`, `Struensee` (i den rækkefølge spørges der).

**Hvilken udgave spilleren hører** (feltet *Is True* på hvert spørgsmål i EndQuiz):

| # | Genstand | Udgave | Tekst (til testlederen) |
|---|---|---|---|
| 1 | Uroksen | sand | Den blev ramt af jægernes pile, flygtede og druknede i en sø. |
| 2 | Hvalfanger | falsk | Det var en regnfrakke. |
| 3 | Egtvedpigen | sand | En kiste lavet af en udhulet egestamme. |
| 4 | Guldhornene | falsk | De blev solgt på DBA. |
| 5 | Struensee | sand | At halshugge Struensee. |

Sandt/falsk skifter (S, F, S, F, S), så en spiller, der altid svarer det samme, kun får 2 eller 3 rigtige.
`randomizeVersions` på EndQuiz vælger i stedet tilfældigt for hver deltager (det, der blev spillet, står i loggen).
Sig ikke facit højt under testen.

**Under testen:** spilleren får ikke at vide, om svaret var rigtigt. Der kommer kun et neutralt klik og en
vibration (`revealAnswer` er slået fra). Resultatet gemmes i loggen som `..._quiz.csv` (spørgsmål, udgave, om den
var sand, hvad spilleren svarede, rigtig/forkert, svartid, antal genhøringer) og som en "quiz score"-linje i
`..._summary.csv`.
