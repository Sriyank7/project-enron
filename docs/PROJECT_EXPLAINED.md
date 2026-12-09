# Project Enron explained in plain English

Read this, then explain it back out loud without notes. If you get stuck on a question, that is the part to ask about.

## The two-minute version

I built and, more importantly, tested a system that scores US companies for accounting-fraud risk. I used about 146,000 company-years from 1990 to 2014, of which 964 are labelled as fraud by the SEC. I trained only on past years and tested on later years, the way a real user would have to.

What I found:
- The best models put about 3-4% of the frauds in the top 1% of firms and about 11-13% in the top 5%. That is roughly 2-4 times better than picking at random, which is real but far from perfect.
- Famous formulas did no better than random on this data: my approximation of the Beneish M-score, and Altman Z, which is built for bankruptcy, not fraud.
- The same model looks 3-4 times better if you split the data at random instead of by time. That is how many projects end up with misleadingly good numbers.
- Turning scores into decisions: the model only pays when missing one fraud costs roughly 85 to 255 times as much as one review. Below that, review nobody. Above that, review everyone. If many frauds go uncaught in the labels, that range moves lower.

## Questions you should be able to answer

**1. Where do the fraud labels come from?**
From SEC enforcement releases (AAERs), collected by researchers. So a company marked clean is really "not caught". That is the biggest limit of the whole project.

**2. What does "train on years up to y minus 2" mean?**
To test year y, the model learns from all years from 1991 up to two years before y. Frauds are only labelled years later, so the two most recent years would be full of frauds that are not labelled yet. Leaving them out avoids teaching the model that fraud is fine.

**3. Why is a random split misleading?**
If you shuffle rows, the same company and neighbouring years appear in both training and testing, so a flexible model can recognise firms it has already seen. Our LightGBM went from about 13-15 frauds in the top 1% to 48-65 under a random split. The simple logistic model barely changed, which shows it was the memorising.

**4. What does "top 1%" mean in numbers?**
Each year about 5,700 firm-years were scored. The top 1% is about 57 firms a year, about 689 over twelve years. Our models found 12-15 frauds in those 689, a precision of about 1.7-2.2%. The base rate is 0.55%, so that is about 3-4 times random.

**5. Why didn't LightGBM beat logistic regression?**
It looked a little better on some counts, but with only 373 frauds, repeated firms and run-to-run noise, the difference is not distinguishable from luck. I measured that with a bootstrap: I re-drew whole firms 1,000 times and every comparison included zero.

**6. What is the serial-fraud fix?**
One company can commit fraud over several years. Without the fix, a model trained on earlier years of a case is tested on later years of the same case. With it, I blank those training labels. LightGBM with raw items jumped from 13 to 25 in the top 1% without it.

**7. Why did Altman fail?**
Altman predicts bankruptcy, meaning weak firms. Fraud firms usually look strong and fast-growing, so the score points the wrong way. As designed it ranked below random.

**8. What is L/c?**
The cost of missing one fraud, measured in units of one review. If a review costs 1 and a missed fraud costs 100, L/c is 100. The model's precision of about 1% means roughly 99 of 100 reviews find nothing, so reviewing only pays if a catch is worth more than about 100 reviews.

**9. What does "coarse screen" mean?**
The model separates the worse 20% of firms (about 1.1% fraud) from the better 80% (about 0.4%) but does not order firms well inside the worse 20%. It is good for narrowing a list, not for naming the single most likely fraud.

**10. Is it self-learning?**
No. It is retrained once a year on a fixed rule. Because labels arrive years late and the labelled base rate fell from 0.74% to 0.34%, the cutoffs also have to be reset every year.

**11. What if many frauds are never caught?**
Then true precision is higher than we measured and reviewing is cheaper to justify. If only a third of frauds are labelled, the window moves from about 85-255 down to about 30-85. We cannot know the true number, so it is a sensitivity analysis.

**12. What are the limits?**
Only 373 test frauds from fewer cases; US data from 1990 to 2014; the M-score is an approximation (one input missing); labels reflect enforcement, not truth; no text, auditor or insider signals because the panel cannot be joined to SEC filings for free; no India results.

## What not to claim
- Not "it detects fraud". Say "it ranks firms by fraud risk, with modest lift".
- Not "it beats Beneish". Say my approximate M-score was near random on this data.
- Not that the cutoffs are fixed or the model learns on its own.
- Nothing about India or live use.
