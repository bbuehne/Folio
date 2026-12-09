# Broken: malformed Mermaid

Expected: an inline error box with the parser message, not a blank or crash.

```mermaid
flowchart LR
    A --> --> B [unclosed
    C -.-x-> ((
```

Unknown diagram type:

```mermaid
notADiagram
    foo bar
```
