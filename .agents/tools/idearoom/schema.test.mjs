import { test } from 'node:test'
import assert from 'node:assert/strict'
import { IdeaDocs } from './schema.mjs'

const page = overrides => IdeaDocs.prepare({
  id: 'example', title: '設計', blocks: [], nodes: [], edges: [], ...overrides,
})
const card = (id, title, extra) => ({ id, title, x: 0, y: 0, ...extra })
const markdown = overrides => IdeaDocs.markdown(page(overrides))

test('正本に取り込み元・編集用メモ・ボードを保持し、Markdown は本文だけにする', () => {
  const doc = page({
    meta: { project: 'project', note: '編集用メモ' },
    origin: { url: 'https://github.com/example/docs/blob/' + 'a'.repeat(40) + '/design.md' },
    blocks: [{ id: 'body', type: 'text', text: '実装条件' }],
    nodes: [card('a', '未掲載の図'), card('b', '補足')],
    edges: [['a', 'b']],
  })
  const saved = JSON.parse(IdeaDocs.serialize(doc))
  assert.equal(saved.page.meta.note, '編集用メモ')
  assert.ok(saved.page.origin.url.endsWith('/design.md'))
  assert.equal(saved.page.nodes.length, 2)
  assert.equal(IdeaDocs.markdown(saved), '# 設計\n\n実装条件\n')
  const adr = page({ tag: 'ADR / ACCEPTED · 12-09' })
  assert.equal(JSON.parse(IdeaDocs.serialize(adr)).page.tag, 'ADR / ACCEPTED · 12-09')
  assert.equal(IdeaDocs.markdown(adr), '# 設計\n\naccepted\n')
})

const graph = {
  nodes: [
    card('a', 'UV0.x = 1.2'), card('b', '範囲: 0〜1 / 0～1'), card('c', 'Composite A / B'),
    card('d', '入力 + 値 → 出力'), card('e', '終点"]\n<script>'),
    card('x', '別の入力'), card('y', '別の出力'), card('z', '孤立付箋', { color: 'note' }),
  ],
  edges: [['a', 'b'], ['b', 'c'], ['c', 'd'], ['d', 'e'], ['x', 'y']],
}

test('中心の前後を末端までたどり、数値・範囲・演算子を保持してラベルを閉じる文字は除く', () => {
  const md = markdown({ ...graph, blocks: [{ id: 'map', type: 'map', center: 'c' }] })
  for (const node of graph.nodes.slice(0, 4)) assert.ok(md.includes('"' + node.title + '"'))
  assert.ok(md.includes('"終点'))
  assert.doesNotMatch(md, /終点"\]|<script>|別の入力|孤立付箋/)
  assert.equal(md.match(/ --> /g).length, 4)
})

test('中心のない図は互いにつながった範囲に分け、循環や未接続カードがあっても重複しない', () => {
  const md = markdown({
    ...graph, edges: [...graph.edges, ['d', 'b']],
    blocks: [{ id: 'map', type: 'map' }, { id: 'again', type: 'map' }],
  })
  const figures = md.split('```mermaid\n').slice(1)
  assert.equal(figures.length, 2)
  assert.doesNotMatch(md, /孤立付箋/)
  assert.doesNotMatch(figures[0], /別の入力/)
  assert.match(figures[1], /別の入力/)
  assert.equal(md.match(/ --> /g).length, 6)
})

const table = { id: 'table', type: 'table', rows: [['項目'], ['A'], ['B']] }
const reference = (block, fields) => page({
  blocks: [block], nodes: [card('node', '参照', { block: block.id, ...fields })],
}).page.nodes[0]

test('カードは表の実在するデータ行だけを参照できる', () => {
  for (const blockRow of [1, 2]) assert.equal(reference(table, { blockRow }).blockRow, blockRow)
  for (const blockRow of [0, 3, 1.5, '1']) assert.throws(() => reference(table, { blockRow }), /IdeaRoom/)
  assert.throws(() => reference({ ...table, rows: [['見出し']] }, { blockRow: 1 }), /表/)
  assert.throws(() => reference({ id: 'p', type: 'text' }, { blockRow: 1 }), /表/)
})

test('並べ替えでは行 ID を優先し、削除された行や重複する行 ID は拒否する', () => {
  const before = { ...table, rowIds: ['a', 'b'] }
  const node = reference(before, { blockRow: 1 })
  assert.equal(node.blockRowId, 'a')
  const moved = { ...table, rows: [['項目'], ['B'], ['A']], rowIds: ['b', 'a'] }
  assert.equal(reference(moved, node).blockRow, 2)
  assert.throws(() => reference({ ...moved, rowIds: ['b', 'c'] }, node), /表/)
  assert.throws(() => page({ blocks: [{ ...table, rowIds: ['a', 'a'] }] }), /重複/)
  assert.throws(() => page({ blocks: [{ ...table, rowIds: ['a'] }] }), /表/)
})

test('小見出しの下で長い項目と短い項目の階層、番号、チェック状態を保持する', () => {
  const blocks = [
    { id: 'h', type: 'subhead', text: '仕様', level: 4 },
    { id: 'a', type: 'bullet', text: '条件', ordinal: 1 },
    { id: 'b', type: 'bullet', text: '詳細', indent: 1 },
    { id: 'c', type: 'text', text: '補足', continued: true },
    { id: 'd', type: 'check', text: '確認', done: true, indent: 1 },
    { id: 'e', type: 'bullet', text: '次の条件', ordinal: 2 },
  ]
  const doc = JSON.parse(IdeaDocs.serialize(page({ blocks })))
  assert.equal(IdeaDocs.markdown(doc), '# 設計\n\n#### 仕様\n\n1. 条件\n    - 詳細：補足\n    - [x] 確認\n2. 次の条件\n')
  for (const fields of [{ indent: 13 }, { indent: -1 }, { ordinal: 0 }, { ordinal: 1.5 }, { level: 4 }]) {
    assert.throws(() => page({ blocks: [{ ...blocks[1], ...fields }] }), /IdeaRoom/)
  }
})

test('通常の識別子は短いコードスパンにし、マークダウンの区切りと改行はエスケープする', () => {
  const code = text => markdown({ blocks: [{ id: 'a', type: 'text', text, runs: [[0, text.length, 'mono']] }] })
  assert.equal(code('UV0.x + _Tex'), '# 設計\n\n`UV0.x + _Tex`\n')
  assert.match(code('a`<b>\nc'), /<code>.*&lt;b&gt;<br>c<\/code>/)
})
