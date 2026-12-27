"""Regenerate the optional cache candidate scorer. Run with Python 3 and NumPy.
Only synthetic folder metadata is used. No files on the computer are enumerated.
Print the replacement array for SmartCache.cs. The output is a shortlist score,
not a deletion decision or a calibrated probability. No dependency at runtime.
"""
import numpy as np


def data(seed, n):
    rng = np.random.default_rng(seed)
    # Simulate both cache-like controls (e.g. hash-named downloads) and
    # paged indexes, ordinary documents and storage folders. Column order:
    # entry-name ratio, sample size, index, secondary index, sibling cache, profile.
    parts = []
    for label, rate, count, signals in [
        (1, (20, 1.1), (12, 1), (.99, .95, .82, .68)),
        (1, (8, 1), (1, 4), (.97, .94, .71, .66)),
        (0, (1, 8), (1, 2), (.20, .09, .12, .25)),
        (0, (12, 1), (3, 1), (.11, .04, .18, .24)),
        (0, (1, 4), (2, 1), (.92, .50, .72, .62)),
        (0, (3, 3), (2, 1), (.23, .15, .55, .28))
    ]:
        parts.append(np.column_stack([rng.beta(*rate, n), rng.beta(*count, n),
            rng.random((n, 4)) < signals, np.full(n, label)]))
    rows = np.vstack(parts)
    return rows[:, :-1], rows[:, -1:]


def sigmoid(raw):
    return 1.0 / (1.0 + np.exp(-raw))


def main():
    x, y = data(278, 400)
    rng = np.random.default_rng(411)
    w = rng.normal(0, .35, (6, 6))
    b = np.zeros(6)
    v = rng.normal(0, .35, (6, 1))
    u = np.zeros(1)
    for _ in range(2200):
        h = np.tanh(x @ w + b)
        delta = (sigmoid(h @ v + u) - y) * (.42 / len(x))
        hidden = (delta @ v.T) * (1 - h * h)
        w -= x.T @ hidden
        b -= hidden.sum(axis=0)
        v -= h.T @ delta
        u -= delta.sum(axis=0)
    rows = np.column_stack([w.T, b, v])
    for row in rows:
        print("            " + ", ".join("%.8f" % a for a in row) + ",")
    print("            %.8f" % u[0])
    x, y = data(519, 200)
    score = sigmoid(np.tanh(x @ w + b) @ v + u)
    print("Synthetic held-out TP, FP, FN",
          np.sum((score > .80) & (y == 1)), np.sum((score > .80) & (y == 0)),
          np.sum((score <= .80) & (y == 1)))
    for row in [[1,.1,1,1,0,0],[1,.1,1,1,1,0],[1,1,1,1,0,0],[1,1,0,0,1,1],[0,.1,1,1,0,0]]:
        print(row, sigmoid(np.tanh(row @ w + b) @ v + u)[0])


if __name__ == '__main__':
    main()
