# Mermaid diagrams

One diagram of each type listed in SPEC 4.1. Syntax checked against Mermaid 12.x docs.

## Flowchart

```mermaid
flowchart LR
    A[Open file] --> B{Changed on disk?}
    B -- yes --> C[Show banner]
    B -- no --> D[Keep rendering]
    C --> E((Done))
    D --> E
```

## Sequence

```mermaid
sequenceDiagram
    participant U as User
    participant F as Folio
    participant D as Disk
    U->>F: Open README.md
    F->>D: Read bytes
    D-->>F: UTF-8 (BOM) CRLF
    F-->>U: Rendered view
```

## Class

```mermaid
classDiagram
    class Document {
        +string Path
        +Encoding Encoding
        +LineEnding Eol
        +bool TrailingNewline
        +Save()
    }
    class Tab
    Tab "1" --> "1" Document
```

## State

```mermaid
stateDiagram-v2
    [*] --> Clean
    Clean --> Dirty: edit
    Dirty --> Clean: save
    Dirty --> Diverged: disk changed
    Diverged --> Clean: reload
    Clean --> [*]
```

## Entity relationship

```mermaid
erDiagram
    WORKSPACE ||--o{ DOCUMENT : contains
    DOCUMENT ||--|{ HEADING : has
    DOCUMENT {
        string path
        string encoding
    }
```

## Gantt

```mermaid
gantt
    title Fixture work
    dateFormat YYYY-MM-DD
    section Corpus
    Markdown fixtures :done, a1, 2026-12-01, 3d
    Encoding variants :active, a2, after a1, 2d
    section Gates
    M0 gate :a3, after a2, 1d
```

## Pie

```mermaid
pie showData
    title Fixture kinds
    "Markdown" : 18
    "Encoding" : 17
    "Broken" : 6
    "Other" : 20
```

## Quadrant

```mermaid
quadrantChart
    title Reach and engagement
    x-axis Low Reach --> High Reach
    y-axis Low Engagement --> High Engagement
    quadrant-1 Expand
    quadrant-2 Promote
    quadrant-3 Re-evaluate
    quadrant-4 Improve
    Campaign A: [0.3, 0.6]
    Campaign B: [0.45, 0.23]
    Campaign C: [0.57, 0.69]
```

## XY chart

```mermaid
xychart-beta
    title "Sales revenue"
    x-axis [jan, feb, mar, apr, may, jun]
    y-axis "Revenue (USD)" 4000 --> 11000
    bar [5000, 6000, 7500, 8200, 9500, 10500]
    line [5000, 6000, 7500, 8200, 9500, 10500]
```

## Timeline

```mermaid
timeline
    title History of Markdown
    2004 : Markdown released
    2014 : CommonMark started
    2017 : GFM spec published
         : Tables and task lists standardised
```

## Mindmap

```mermaid
mindmap
  root((Folio))
    Formats
      Markdown
      HTML
      LaTeX
    Safety
      Byte exact saves
      External change detection
```

## Git graph

```mermaid
gitGraph
   commit
   commit
   branch develop
   checkout develop
   commit
   commit
   checkout main
   merge develop
   commit
```
