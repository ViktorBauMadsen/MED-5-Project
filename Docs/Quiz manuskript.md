# Quiz — manuskript

Fem sandt/falsk-spørgsmål, ét pr. genstand. Formålet er at se, om spillerne har lært noget om genstandene
undervejs.

**Hvornår:** der er ingen slutquiz mere. Lige efter man har valgt den ægte genstand og hørt "Det var korrekt",
kommer spørgsmålet om den genstand. Først derefter bliver man ført videre til næste rum. Man er altså helt færdig
med én genstand, før den næste starter. Efter det sidste spørgsmål (Struensee) slutter spillet der, hvor spilleren
står: `Outro` og så `Point N`. Der er intet slutrum (`teleportToFinalRoom` på GuidedNavigation er slået fra).

**Et spørgsmål:** `Quiztid`, `Husk knapperne` ("højre = rigtig, venstre = forkert"; gruppens beslutning: før
spørgsmålet, så spilleren er klar), spørgsmålet (`slutning`), så **én** påstand, som er optaget i to udgaver: en
sand (`rigtig`) og en falsk (`forkert`). Knapperne bliver kun sagt i `Husk knapperne`, altså én gang pr. spørgsmål.
Man kan svare, så snart påstanden er læst op. Sideknappen gentager spørgsmål + påstand. Rigtigt svar = "Det var korrekt" (+ evt. "Plus point").
Forkert svar = "Hov, det er vidst ikke helt rigtigt".

**Knapper:** øverste knap bagpå på **højre** controller = **sandt**, på **venstre** controller = **falsk**
(kan byttes med `trueHand` på EndQuiz). Sideknap (begge) = hør spørgsmål, påstand og påmindelse igen.

**Point:** 1000 point pr. rigtigt svar (`pointsPerCorrect`). Til sidst, efter outroen, siger fortælleren `Point N`
(N = 0, 1000 … 5000). Pointene står også i loggen (`QuizFinished` og "# quiz score" i `_summary.csv`).

**Filer** i `Assets/Audio/Narration/Final Quiz` (kør **MED5 > Set Up End Quiz** og gem scenen, når I ændrer dem).
Liste over hvad der mangler: `Docs/Lydfiler feedback 25 nov.md`.

| Fil | Bruges til |
|---|---|
| `Quiztid` | Før hvert spørgsmål (quiztid, point; ikke knapper) |
| `<genstand>/Sidste spørgsmål slutning…` | Spørgsmålet (spilles først) |
| `<genstand>/Sidste spørgsmål rigtig…` | Den sande påstand |
| `<genstand>/Sidste spørgsmål forkert…` | Den falske påstand |
| `Husk knapperne` | Lige efter `Quiztid`, før hvert spørgsmål |
| `Plus point` | Efter et rigtigt svar (valgfri) |
| `Outro` | Slutningen af spillet, efter det sidste spørgsmål ("Tak fordi du hjalp Nationalmuseet…") |
| `Point 0` … `Point 5000` | Pointene, allersidst (efter outroen) |

Mapper: `Uroksen`, `Hvalfanger`, `Egtvedpigen`, `Guldhornene`, `Struensee`. Mappenavnet skal stå i genstandens
navn i rummet (fx "Uroksen" i "Uroksen fra Vig"), så det rigtige spørgsmål kommer efter det rigtige rum.

## Påstande

Vejlederen syntes, de falske påstande var for langt ude ("solgt på DBA", "selfiestang"). De skal være
**realistiske**, så man faktisk skal have lyttet til historien. Forslag:

| # | Genstand | Spørgsmål | Sand påstand | Falsk påstand (ny) | Spilles som |
|---|---|---|---|---|---|
| 1 | Uroksen | Hvordan døde uroksen fra Vig? | Den blev ramt af jægernes pile, flygtede og druknede i en sø. | Den blev ramt af jægernes pile og døde på stedet. | sand |
| 2 | Hvalfanger | Hvad blev hvalfangerdragten brugt til? | At holde fangeren tør og flydende under hvalfangst på havet. | Den blev kun brugt til fest, når fangerne kom hjem med en hval. | **falsk** |
| 3 | Egtvedpigen | Hvad blev Egtvedpigen begravet i? | En kiste lavet af en udhulet egestamme. | En kiste lavet af en udhulet birkestamme. | sand |
| 4 | Guldhornene | Hvad skete der med de ægte guldhorn? | De blev stjålet og smeltet om. | De gik tabt, da Christiansborg brændte. | **falsk** |
| 5 | Struensee | Hvad blev Struensee-øksen brugt til? | At halshugge Struensee. | Den blev båret af kongens livgarde ved parader. | sand |

Hver falsk påstand ligner den sande, men har én forkert detalje (døde på stedet / druknede, eg / birk, fest /
fangst). Så kan man kun afsløre den, hvis man har lyttet til historien.

Sandt/falsk skifter (S, F, S, F, S), så en spiller, der altid svarer det samme, kun får 2 eller 3 rigtige.
`randomizeVersions` på EndQuiz vælger i stedet tilfældigt for hver deltager (det, der blev spillet, står i loggen).

### Sværere alternativer (hvis I vil gøre quizzen sværere)

Skrevet ud fra almindelig viden om genstandene, **ikke** tjekket mod jeres egne optagelser. Brug kun dem, som
fortællingen faktisk nævner.

| Genstand | Sand | Falsk |
|---|---|---|
| Uroksen | Uroksen fra Vig er over 10.000 år gammel. | Uroksen fra Vig er omkring 1.000 år gammel. |
| Hvalfanger | Dragten er syet af sælskind. | Dragten er syet af uld. |
| Egtvedpigen | Egtvedpigen var en ung pige på 16-18 år. | Egtvedpigen var en gammel kvinde på over 60. |
| Guldhornene | Tyven var en guldsmed. | Tyven var en svensk soldat. |
| Struensee | Struensee var kongens læge. | Struensee var kongens kok. |

## Under testen

Svaret afsløres med stemmen ("Det var korrekt" / "Hov…"). `revealAnswer` styrer kun den ekstra klokke og
vibration. Resultatet gemmes i loggen som `..._quiz.csv` (spørgsmål, udgave, om den var sand, hvad spilleren svarede,
rigtig/forkert, svartid, antal genhøringer) og som en "quiz score"-linje i `..._summary.csv`.
