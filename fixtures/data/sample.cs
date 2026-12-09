using System;
using System.Collections.Generic;

namespace Fixtures;

public record Person(string Name, int Age);

public static class Program
{
    public static void Main(string[] args)
    {
        var people = new List<Person> { new("Ada", 36), new("Linus", 28) };
        foreach (var p in people) Console.WriteLine($"{p.Name} is {p.Age}");
    }
}
