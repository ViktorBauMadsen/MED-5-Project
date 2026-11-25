# Lydfiler efter vejleder-feedback (25. nov)

Koden er klar til alle replikkerne herunder. Den bruger dem, så snart de ligger de rigtige steder med de rigtige
navne, og I har kørt menuerne og gemt scenen. Indtil da spiller spillet de gamle filer, eller springer
replikken over.

`Narration` = `Assets/Audio/Narration`, `Final Quiz` = `Assets/Audio/Narration/Final Quiz`. Filtypen er ligegyldig
(.mp3 / .wav). Husk **Load Type = Decompress On Load**, som på de andre stemmefiler.

**Spillets forløb nu:** historie → vælg genstand → "Det var korrekt" → Quiztid → Husk knapperne → spørgsmål →
påstand → svar → videre til næste rum. Efter det sidste spørgsmål (Struensee) slutter spillet der:
Outro → Point.

**Knapperne:** sideknappen = hør (genstand / spørgsmål igen), den øverste knap = vælg / svar
(højre = rigtig, venstre = forkert). Hver quiz-runde siger knapperne én gang, i "Husk knapperne".

---

## 1. Optages igen (samme filnavn, overskriv filen)

Når I overskriver en fil og beholder navnet, finder scenen den selv.

**Rum 3-5** (vejleder: knapperne forklares kun i de første to rum) får den gamle optagelse "Vælg nu en af
genstandene", som nu ligger som `Narration/Vælg nu en af genstandene` (skal ikke optages igen).

### Narration/Vælg imellem de to genstande (rum 2, og når spilleren går i stå)
"Der står en genstand til venstre og en til højre. Venstre controller er til venstre genstand, og højre controller
til højre genstand. Mærk efter dem med controllerne. Sideknappen fortæller om genstanden, og den øverste knap vælger
den."

### Narration/Room intro (rum 1)
"Nu skal du finde den ægte genstand. Der står en til venstre for dig og en til højre. Venstre controller er til
venstre genstand, og højre controller til højre genstand. Ræk ud med controllerne. De vibrerer mere, jo tættere du
kommer. Tryk på sideknappen for at høre om genstanden i den side. Når du ved, hvilken der er ægte, så tryk på den
øverste knap i samme side."

### Alle fem falske påstande (`… forkert`): mere realistiske og lidt sværere
Hver falsk påstand ligner den sande, men har en detalje, der er forkert. Man skal have lyttet til historien for at
afsløre den.

- `Final Quiz/Uroksen/Sidste spørgsmål forkert`: "Den blev ramt af jægernes pile og døde på stedet."
- `Final Quiz/Hvalfanger/Sidste spørgsmål forkert (1)`: "Den blev kun brugt til fest, når fangerne kom hjem med en hval."
- `Final Quiz/Egtvedpigen/Sidste spørgsmål forkert (4)`: "En kiste lavet af en udhulet birkestamme."
- `Final Quiz/Guldhornene/Sidste spørgsmål forkert (3)`: "De gik tabt, da Christiansborg brændte."
- `Final Quiz/Struensee/Sidste spørgsmål forkert (2)`: "Den blev båret af kongens livgarde ved parader."

Med de nuværende indstillinger hører spilleren den falske udgave hos Hvalfanger og Guldhornene (S, F, S, F, S). De
andre tre bruges, hvis I slår `randomizeVersions` til eller ændrer **Is True** på EndQuiz.

### Final Quiz/Outro (slutningen af spillet, før pointene)
"Tak fordi du hjalp Nationalmuseet med at finde de ægte genstande. Dine svar er givet videre til museets eksperter."

Ret også feltet **False Text** på hvert spørgsmål på EndQuiz i scenen til de nye tekster (bruges i loggen og af
testlederen). Scenen har stadig de gamle tekster gemt.

## 2. Nye filer

### Narration/Voiceover første historie
"Du bliver nu ført til den første historie."

### Final Quiz/Quiztid (før hvert spørgsmål)
"Quiztid! Du får et spørgsmål om genstanden og en påstand. Hvert rigtigt svar giver 1000 point."

### Final Quiz/Husk knapperne (lige efter Quiztid, før spørgsmålet)
"Er påstanden rigtig, så tryk på den øverste knap på højre controller. Er den forkert, så tryk på venstre.
Sideknappen gentager spørgsmålet."

### Final Quiz/Plus point (efter "Det var korrekt" i quizzen)
"Plus 1000 point!"

### Final Quiz/Point 0 … Point 5000 (allersidst, efter Outro)
- **Point 0:** "Du fik 0 point. Måske skal du høre historierne igen! Du kan nu tage headsettet af."
- **Point 1000:** "Du fik 1000 point ud af 5000. Du kan nu tage headsettet af."
- **Point 2000:** "Du fik 2000 point ud af 5000. Du kan nu tage headsettet af."
- **Point 3000:** "Du fik 3000 point ud af 5000. Flot! Du kan nu tage headsettet af."
- **Point 4000:** "Du fik 4000 point ud af 5000. Rigtig flot! Du kan nu tage headsettet af."
- **Point 5000:** "Alle 5000 point! Du er en ægte museumsekspert! Du kan nu tage headsettet af."

## 3. Kun hvis de nuværende optagelser siger "sidste"

- `Final Quiz/Uroksen/Sidste spørgsmål slutning`: "Hvordan døde uroksen fra Vig?"
- `Final Quiz/Hvalfanger/Sidste spørgsmål slutning (1)`: "Hvad blev hvalfangerdragten brugt til?"
- `Final Quiz/Struensee/Sidste spørgsmål slutning (2)`: "Hvad blev Struensee-øksen brugt til?"
- `Final Quiz/Guldhornene/Sidste spørgsmål slutning (3)`: "Hvad skete der med de ægte guldhorn?"
- `Final Quiz/Egtvedpigen/Sidste spørgsmål slutning (4)`: "Hvad blev Egtvedpigen begravet i?"

Bruges ikke længere: `Final Quiz/Intro til sidste spørgerunde` og `Narration/Voiceover sidste rum` (der er ingen
slutquiz og intet slutrum mere).

---

**Derefter:** kør **MED5 > Set Up Feedback Sounds** og **MED5 > Set Up End Quiz**, og gem scenen.

**Uden de nye filer:** ingen Quiztid / Husk knapperne / Plus point = stille på det sted. Ingen Point-fil = testlederen
kan se pointene i Console og i desktop-hjælpeboksen ("SLUT: 3000 point") og siger dem højt.
