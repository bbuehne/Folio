export interface Person {
  name: string;
  age: number;
}

export function describe(p: Person): string {
  return `${p.name} is ${p.age}`;
}

const people: Person[] = [{ name: 'Ada', age: 36 }];
people.forEach((p) => console.log(describe(p)));
