/**
 * Chart specs shared by the Vega tests (folio-7aq.8): the node render test, the jsdom sanitizer test, the
 * Playwright test and the fixture all draw from these shapes.
 */
export const BAR_VEGA_LITE = {
  $schema: 'https://vega.github.io/schema/vega-lite/v6.json',
  description: 'Sales by region',
  data: {
    values: [
      { region: 'North', sales: 28 },
      { region: 'South', sales: 55 },
      { region: 'East', sales: 43 },
      { region: 'West', sales: 91 },
    ],
  },
  mark: 'bar',
  encoding: {
    x: { field: 'region', type: 'nominal', title: 'Region' },
    y: { field: 'sales', type: 'quantitative', title: 'Sales (units)' },
  },
  title: 'Sales by region',
};

export const LINE_VEGA_LITE = {
  data: {
    values: [
      { day: 1, a: 3, s: 'x' },
      { day: 2, a: 5, s: 'x' },
      { day: 3, a: 4, s: 'x' },
      { day: 1, a: 2, s: 'y' },
      { day: 2, a: 6, s: 'y' },
      { day: 3, a: 7, s: 'y' },
    ],
  },
  mark: { type: 'line', point: true },
  encoding: {
    x: { field: 'day', type: 'quantitative', title: 'Day' },
    y: { field: 'a', type: 'quantitative', title: 'Count' },
    color: { field: 's', type: 'nominal', title: 'Series' },
  },
};

export const SCATTER_VEGA_LITE = {
  data: {
    values: [
      { x: 1, y: 2, g: 'a' },
      { x: 2, y: 4, g: 'b' },
      { x: 3, y: 3, g: 'a' },
      { x: 4, y: 8, g: 'b' },
    ],
  },
  mark: 'point',
  encoding: {
    x: { field: 'x', type: 'quantitative' },
    y: { field: 'y', type: 'quantitative' },
    shape: { field: 'g', type: 'nominal' },
    size: { value: 80 },
  },
};

export const LAYERED_VEGA_LITE = {
  data: {
    values: [
      { a: 'A', b: 28 },
      { a: 'B', b: 55 },
      { a: 'C', b: 43 },
    ],
  },
  layer: [
    { mark: 'bar', encoding: { x: { field: 'a', type: 'nominal' }, y: { field: 'b', type: 'quantitative' } } },
    { mark: { type: 'text', dy: -6 }, encoding: { x: { field: 'a', type: 'nominal' }, y: { field: 'b', type: 'quantitative' }, text: { field: 'b', type: 'quantitative' } } },
    { mark: { type: 'rule', strokeDash: [4, 2] }, encoding: { y: { aggregate: 'mean', field: 'b', type: 'quantitative' } } },
  ],
};

/** A hand-written Vega spec: a gradient fill, a clip path (the group), a legend, a link and an image mark. */
export const BAR_VEGA = {
  $schema: 'https://vega.github.io/schema/vega/v6.json',
  width: 200,
  height: 120,
  padding: 5,
  data: [{ name: 'table', values: [{ category: 'A', amount: 28 }, { category: 'B', amount: 55 }, { category: 'C', amount: 43 }] }],
  scales: [
    { name: 'xscale', type: 'band', domain: { data: 'table', field: 'category' }, range: 'width', padding: 0.1 },
    { name: 'yscale', domain: { data: 'table', field: 'amount' }, nice: true, range: 'height' },
  ],
  axes: [
    { orient: 'bottom', scale: 'xscale', title: 'Category' },
    { orient: 'left', scale: 'yscale', title: 'Amount' },
  ],
  marks: [
    {
      type: 'rect',
      from: { data: 'table' },
      encode: {
        enter: {
          x: { scale: 'xscale', field: 'category' },
          width: { scale: 'xscale', band: 1 },
          y: { scale: 'yscale', field: 'amount' },
          y2: { scale: 'yscale', value: 0 },
          fill: { value: { gradient: 'linear', x1: 0, y1: 0, x2: 0, y2: 1, stops: [{ offset: 0, color: '#4c78a8' }, { offset: 1, color: '#9ecae9' }] } },
          href: { value: 'https://evil.example/click' },
          tooltip: { signal: 'datum' },
        },
      },
    },
    { type: 'image', encode: { enter: { url: { value: 'https://evil.example/pixel.png' }, x: { value: 0 }, y: { value: 0 }, width: { value: 10 }, height: { value: 10 } } } },
  ],
};

export const stringify = (spec: unknown): string => JSON.stringify(spec, null, 2);
