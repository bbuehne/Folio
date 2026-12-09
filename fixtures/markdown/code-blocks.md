# Code blocks

```csharp
using System;

public sealed class Greeter
{
    public string Greet(string name) => $"Hello, {name}!";
}
```

```typescript
interface User { id: number; name: string }
export const greet = (u: User): string => `Hello, ${u.name}`;
```

```python
def fib(n: int) -> int:
    return n if n < 2 else fib(n - 1) + fib(n - 2)

print([fib(i) for i in range(10)])
```

```json
{ "name": "folio", "version": "0.1.0", "tags": ["a", "b"] }
```

```yaml
key: value
list:
  - one
  - two
```

```bash
set -euo pipefail
echo "hello" | tr a-z A-Z
```

```powershell
Get-ChildItem -Recurse | Where-Object Length -gt 1MB
```

```sql
SELECT id, name FROM users WHERE active = 1 ORDER BY name;
```

```html
<div class="x"><p>Hello</p></div>
```

```css
.a > .b { color: rgb(10 20 30 / 50%); }
```

```diff
- old line
+ new line
```

```rust
fn main() { println!("hi"); }
```

```go
func main() { fmt.Println("hi") }
```

```
No language specified, plain text.
```

```unknownlang
Unknown language should fall back to plain text, not error.
```

~~~markdown
Tilde fence containing a nested ``` backtick fence marker
~~~

Inline `code span` and a long line for horizontal scroll:

```text
0123456789012345678901234567890123456789012345678901234567890123456789012345678901234567890123456789012345678901234567890123456789
```
