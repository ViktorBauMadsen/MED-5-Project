# Slut-quiz — manuskript

Fem lette spørgsmål efter sidste rum. Formålet er at se, om spillerne har lært noget om genstandene undervejs.
Spørgsmålene er skrevet ud fra kendte fakta om genstandene. **Tjek hvert spørgsmål op mod det, fortælleren
faktisk siger i rummet**, inden I tester. Svaret skal kunne høres i spillet. Ret teksten her og i Unity
(EndQuiz-komponenten på Museum) hvis noget ikke passer.

**Knapper (samme som i rummene):** sideknap = hør det svar igen, øverste knap bagpå = vælg det svar.
Venstre controller = venstre svar, højre controller = højre svar.

**Optagelse:** læg filerne i `Assets/Audio/Narration/Quiz` med præcis de filnavne, der står nedenfor (mp3/wav).
Kør derefter **MED5 > Set Up End Quiz** og gem scenen.
Hvis et spørgsmål ikke er optaget, spiller spillet en blød klokke. Så læser testlederen spørgsmålet og begge svar
højt, og spilleren svarer med knapperne. Der er `readAloudTime` (8 s) til oplæsningen.

| Fil | Tekst |
|---|---|
| `Quiz intro` | Til sidst får du fem korte spørgsmål om det, du har hørt. Til hvert spørgsmål hører du ét svar til venstre og ét til højre. Tryk på sideknappen for at høre et svar igen, og tryk på den øverste knap for at vælge det. |
| `Quiz 1 spørgsmål` | Hvordan døde uroksen fra Vig? |
| `Quiz 1 venstre` | Den blev ramt af jægernes pile, flygtede og druknede i en sø. ✅ |
| `Quiz 1 højre` | Den blev gammel og døde i en stald. |
| `Quiz 2 spørgsmål` | Hvad var hvalfangerdragten lavet til? |
| `Quiz 2 venstre` | At holde dansere varme til en fest. |
| `Quiz 2 højre` | At holde fangeren tør og flydende under hvalfangst på havet. ✅ |
| `Quiz 3 spørgsmål` | Hvad blev Egtvedpigen begravet i? |
| `Quiz 3 venstre` | En pyramide af sten. |
| `Quiz 3 højre` | En kiste lavet af en udhulet egestamme. ✅ |
| `Quiz 4 spørgsmål` | Hvad skete der med de ægte guldhorn? |
| `Quiz 4 venstre` | De blev stjålet og smeltet om. ✅ |
| `Quiz 4 højre` | De blev sendt til et museum i Rom. |
| `Quiz 5 spørgsmål` | Hvad blev Struensee-øksen brugt til? |
| `Quiz 5 venstre` | At fælde træer i kongens skov. |
| `Quiz 5 højre` | At halshugge Struensee. ✅ |
| `Quiz outro` | Tak fordi du spillede. Du kan nu tage headsettet af. |

✅ = rigtigt svar. Rigtig side skifter (V, H, H, V, H), så en spiller, der altid trykker på samme side, kun får 2 eller 3
rigtige. Sig ikke de rigtige svar højt under testen.

**Under testen:** spilleren får ikke at vide, om svaret var rigtigt. Der kommer kun et neutralt klik og en
vibration (`revealAnswer` er slået fra). Resultatet gemmes i loggen som `..._quiz.csv` (svar, svartid, antal
genhøringer) og som en "quiz score"-linje i `..._summary.csv`.
