# Math (KaTeX)

Inline math: the identity $e^{i\pi} + 1 = 0$ and a fraction $\frac{a}{b}$ in a sentence.

A price like $5 and $10 should ideally not be treated as math when there is no closing pair on the line.

Block math with double dollars:

$$
\int_{-\infty}^{\infty} e^{-x^2}\,dx = \sqrt{\pi}
$$

Another block, a matrix:

$$
A = \begin{pmatrix} a & b \\ c & d \end{pmatrix}, \quad \det A = ad - bc
$$

Math fence:

```math
\sum_{n=1}^{\infty} \frac{1}{n^2} = \frac{\pi^2}{6}
```

Aligned equations:

```math
\begin{aligned}
(x+y)^2 &= x^2 + 2xy + y^2 \\
(x-y)^2 &= x^2 - 2xy + y^2
\end{aligned}
```
