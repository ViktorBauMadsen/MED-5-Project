# Guide: how to do the data analysis

Comparing **Simulated blind** (blindfolded sighted students) with **Normal vision**.
The four blind participants are handled separately (step 9).

Tools: Google Sheets or Excel for the basics, **JASP** (free, jasp-stats.org) for the tests. Paste your sheet into JASP and it gives you tests, effect sizes and Cronbach's alpha with a few clicks.

---

## Step 1 – Put all data in one sheet

One row per participant. Columns:

- ID (P01, P02 …)
- Condition (Simulated blind / Normal vision)
- Background: age, gaming experience, VR experience
- Each of the 8 Likert statements (1–5)
- Quiz score (0–5)
- Any other scores you have (e.g. correct choices, time)

Sort the rows by condition, so each group's numbers sit together in one block. That makes the formulas easy.

Keep the 4 blind participants in a separate block. They are not part of the group comparison.

---

## Step 2 – Make a total Likert score per participant

Besides each statement on its own, calculate one overall experience score: the average of the 8 statements.

- Formula: `=AVERAGE(D2:K2)` (D–K = the 8 statements)
- Check that no statement is worded the other way round ("negatively worded"). Yours are all positive, so nothing needs reversing.
- Optional: **Cronbach's alpha** tells you whether the 8 statements measure the same thing. 0.7 or higher = acceptable. JASP: Reliability → Single-Test Reliability Analysis. If it is low, report the statements separately instead of the total.

---

## Step 3 – Descriptive statistics per group (always do this)

For each measure (each Likert statement, the Likert total, the quiz score, any other scores), calculate per group:

| What | Tells you | Google Sheets / Excel |
|---|---|---|
| **n** | How many people | `=COUNT(range)` |
| **Mean (M)** | The average | `=AVERAGE(range)` |
| **Standard deviation (SD)** | How much people differ from the average (small = they agree) | `=STDEV.S(range)` – use `.S`, not `.P`, because you have a sample |
| **Median (Mdn)** | The middle value; better than the mean for Likert answers | `=MEDIAN(range)` |
| **Min–max** | The spread | `=MIN(range)` and `=MAX(range)` |

How to read the SD: if Normal vision has M = 4.5, SD = 0.3 and Simulated blind has M = 3.8, SD = 1.2, the blindfolded group was lower on average and also much more divided.

Put the results in one table:

| Measure | Simulated blind M (SD) | Mdn | Normal vision M (SD) | Mdn |
|---|---|---|---|---|
| 1 Jeg vidste, hvad jeg skulle gøre | | | | |
| 2 Jeg kunne høre, hvor lydene kom fra | | | | |
| … | | | | |
| Likert total | | | | |
| Quiz score | | | | |

---

## Step 4 – Visualise

- Bar chart of the means with error bars showing the SD: one pair of bars (Simulated blind vs Normal vision) per Likert statement.
- With few participants, a **dot plot** (every person is a dot) or a **box plot** is even better, because readers can see each person.

---

## Step 5 – Check whether your data is "normal"

The right test depends on whether the data looks like a bell curve.

- **Likert answers and small scores (0–5)** are never really normal. Treat them as **ordinal** (ordered categories).
- **Real measurements like time** may be normal. Check with the **Shapiro–Wilk test** (JASP: Descriptives → Distribution tests). p > 0.05 = you can treat the data as normal.

---

## Step 6 – Choose the test and find the p-value

| Data | Test | How |
|---|---|---|
| Each Likert statement, quiz score, other 0–5 scores | **Mann–Whitney U** – compares two groups without assuming normal data | JASP: T-Tests → Independent Samples T-Test → tick "Mann-Whitney" |
| Likert total score, time (if normal) | **Welch's t-test** – compares two group means; does not assume equal spread or equal group sizes | Sheets/Excel: `=T.TEST(group1, group2, 2, 3)` (2 = two-tailed, 3 = Welch). JASP: same menu, tick "Welch" |
| Yes/no counts, e.g. "completed without help: yes/no" | **Fisher's exact test** – for small counts in a 2×2 table | JASP: Frequencies → Contingency Tables → Fisher's exact test |

**How to read the p-value:** the probability of seeing a difference this big if there were really no difference between the groups.

- **p < 0.05** → the difference is **statistically significant**.
- **p ≥ 0.05** → you **cannot show** a difference. It does **not** prove the groups are the same, especially with small groups.

---

## Step 7 – Report the effect size, not just p

With small groups, a real difference often comes out as "not significant". The effect size shows how **big** the difference is, regardless of group size.

| Test | Effect size | Small / medium / large |
|---|---|---|
| Welch's t-test | **Cohen's d** (JASP: tick "Effect size") | 0.2 / 0.5 / 0.8 |
| Mann–Whitney U | **Rank-biserial r** (JASP shows it automatically) | 0.1 / 0.3 / 0.5 |
| Fisher's exact test | **Odds ratio** | – |

**Don't test everything.** With 8 statements plus other scores, one may come out "significant" by pure chance. Do this instead:

1. Choose **3–5 main comparisons** before you look at the results (e.g. Likert total, quiz score, statement 1 "knew what to do", statement 2 "could hear where sounds came from", statement 3 "vibrations helped").
2. Test those. Report everything else only descriptively (step 3).
3. If your supervisor asks about it: the **Holm–Bonferroni correction** adjusts the p-values for doing several tests.

---

## Step 8 – Write the results

Use the same format every time:

> Simulated-blind participants rated "Jeg kunne høre, hvor lydene kom fra" higher (Mdn = 5, M = 4.6, SD = 0.5) than normal-vision participants (Mdn = 4, M = 3.9, SD = 0.8), *U* = 9.5, *p* = .04, *r* = .58.

> The Likert total did not differ significantly between simulated-blind (M = 4.1, SD = 0.6) and normal-vision participants (M = 4.3, SD = 0.4), Welch's *t*(8.7) = −0.71, *p* = .50, *d* = 0.39.

(The numbers above are examples, not your results.)

Always give: both groups' M (SD) or Mdn → the test → the test value → p → the effect size.

---

## Step 9 – The four blind participants

Do **not** put them in the statistics (4 people, a different group from blindfolded students). Use them as **case studies**:

- Report each blind participant's Likert answers and quiz score next to the two groups' means.
- Look at where each one falls: inside the Simulated-blind range → the simulation was a fair stand-in on that point; outside → an important finding for the discussion.
- Combine with their interviews (step 10).

---

## Step 10 – The interviews (Braun & Clarke thematic analysis)

1. **Get to know the data:** transcribe in Danish and check the transcripts against the recordings.
2. **Code:** mark everything relevant with short labels, e.g. "couldn't find the side button", "liked the arrow sound".
3. **Search for themes:** group the codes, e.g. controls, spatial audio, vibration, storytelling, engagement.
4. **Review the themes:** does each theme hold across the transcripts?
5. **Name and define** each theme in one or two sentences.
6. **Write it up** with quotes, and **compare the themes between the groups**: which themes appear only or mostly among Simulated blind, Normal vision, or the blind participants?

---

## Step 11 – Combine everything (triangulation)

Use the interviews to explain the numbers. Example: a low score on "Jeg vidste, hvad jeg skulle gøre" + interview quotes about not finding the button = one finding, supported by two methods.

A simple table helps:

| Theme | Likert / quiz result | Interview evidence | Conclusion |
|---|---|---|---|
| Controls | | | |
| Spatial audio | | | |
| Vibration | | | |
| Storytelling / learning | | | |
| Engagement / immersion | | | |

---

## Step 12 – Limitations to write down

- **Small groups** → low power: real differences may not reach p < .05. Results are trends, not proof.
- **Convenience sampling** (students) → results do not generalise.
- **Blindfolded ≠ blind**: blindfolded students lack the non-visual habits blind people have, but they remember what a VR scene and a controller look like.
- **How the conditions were assigned** (randomly or chosen) – write down which.
- **Testing differences**: dates, builds, headsets, facilitators.
- **Likert scale inspired by UES-SF**, but adapted – not the validated original.

---

## Checklist

- [ ] One sheet, one row per participant, sorted by condition
- [ ] Likert total per participant (+ Cronbach's alpha)
- [ ] n, M, SD, Mdn, min–max per group for every measure
- [ ] Charts (dot plot / box plot or bars with SD)
- [ ] 3–5 main comparisons chosen
- [ ] Tests: Mann–Whitney U (Likert, scores), Welch's t-test (totals, time), Fisher's exact (yes/no)
- [ ] p-value + effect size for every test
- [ ] Blind participants as case studies next to the groups
- [ ] Thematic analysis of the interviews
- [ ] Triangulation table
- [ ] Limitations
