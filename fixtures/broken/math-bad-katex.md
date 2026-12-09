# Broken: bad KaTeX

Expected: inline error box (or KaTeX error styling with message); rest of the page renders.

Inline: $\frac{1}{$ and $\undefinedcommand{x}$ in a sentence.

Block with unbalanced braces:

$$
\begin{matrix} a & b \ c
$$

Fence:

```math
\sum_{i=1^n x_i
```
