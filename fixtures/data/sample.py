from dataclasses import dataclass


@dataclass
class Person:
    name: str
    age: int


def describe(p: Person) -> str:
    return f"{p.name} is {p.age}"


if __name__ == "__main__":
    print(describe(Person("Ada", 36)))
