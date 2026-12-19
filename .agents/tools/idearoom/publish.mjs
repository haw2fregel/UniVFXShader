import { posix as path } from 'node:path'
import { IdeaDocs } from './schema.mjs'

// 読者や他の設計書が参照するパスは固定。ページの名前変更・移動には追従させない。
const decisions = [
  '0001-pure-hlsl-and-vfxgraph-removal.md',
  '0002-property-renaming-and-migration.md',
  '0003-generated-shader-output-and-test-layout.md',
  '0004-target-environments-and-distribution.md',
  '0005-bake-first-and-customdata-workflow.md',
  '0006-single-source-hlsl-and-bake-specialization.md',
  '0007-external-input-components-and-single-particle.md',
  '0008-fakelight-point-origin-and-bounds-removal.md',
  '0009-single-particle-simulation-modes.md',
  '0010-particle-standard-streams-and-virtual-window.md',
  '0011-mesh-deformations-and-vrchat-asset-bake.md',
  '0012-spatial-field-normalized-input.md',
  '0013-composite-shared-scalar-inputs.md',
]
const chapters = Array.from({ length: 6 }, (_, i) => 'uv2-d' + (i + 1))
export const articles = new Map([
  ['DESIGN.md', ['uv2-design', ...chapters]],
  ['ROADMAP.md', ['uv2-roadmap']],
  ['docs/features.md', ['uv2-features']],
  ['docs/development.md', ['uv2-development']],
  ...decisions.map(file => ['docs/decisions/' + file, ['uv2-adr' + file.slice(0, 4)]]),
])
export const required = ['uv2-start', 'uv2-decisions', 'uv2-composite', ...Array.from(articles.values()).flat()]

const target = new Map()
for (const [file, ids] of articles) {
  for (const id of ids) target.set(id, file + (chapters.includes(id) ? '#' + id : ''))
}

const otherDocs = [
  'CHANGELOG.md', 'DOCUMENTATION.md', 'docs/decisions/', 'docs/design/', 'docs/research/',
  '.agents/rules/tests.md', '.agents/rules/univfx-impl.md', '.agents/tools/automation/README.md',
]
const paths = new Map([
  ...[...articles.keys(), ...otherDocs, ...chapters.map(id => target.get(id))].map(file => [file, file]),
  ...decisions.map(file => [file.slice(0, 4), 'docs/decisions/' + file]),
])

// パスは信頼済みの対応表からのみ解決し、コードや図の中の文字列は変更しない。
const escapedPaths = new Map([...paths].map(([key, to]) => [IdeaDocs.escape(key), to]))
const pattern = [...escapedPaths.keys()].sort((a, b) => b.length - a.length)
  .map(key => key.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')).join('|')
const refs = new RegExp('(?<!\\\\)\\x60[^\\x60\\r\\n]*\\x60|<code>.*?</code>|(?<![A-Za-z0-9_./])(' + pattern + ')(?![A-Za-z0-9_/]|\\\\[_#]|\\.[A-Za-z0-9])', 'gu')
function relative(file, to) {
  if (to.startsWith(file + '#')) return to.slice(file.length)
  const value = path.relative(path.dirname(file), to)
  return to.endsWith('/') ? (value || '.') + '/' : value
}
const link = (file, to, label) => '[' + label + '](' + relative(file, to) + ')'
const pageMD = id => 'docs/idearoom/' + id + '.md'

function paragraph(file, page, pages, block, body) {
  const ids = block.links ?? []
  if (page.id === 'uv2-design' && ids.length === 1 && chapters.includes(ids[0]) && block.type === 'text') {
    return '- [' + body + '](#' + ids[0] + ')'
  }
  const used = new Set()
  if (block.type === 'map' && block.boardPage) {
    const to = pageMD(block.boardPage)
    body = body.replace('(./' + block.boardPage + '.md)', '(' + relative(file, to) + ')')
    used.add(to)
  }
  const text = block.type === 'code' || block.type === 'map' ? body : body.replace(refs, (match, key) => {
    if (!key) return match
    if (/^\d{4}$/.test(key) && !ids.includes('uv2-adr' + key)) return match
    const to = escapedPaths.get(key)
    used.add(to)
    if (key === 'docs/decisions/') used.add(pageMD('uv2-decisions'))
    return link(file, to, key)
  })
  const rest = []
  for (const id of ids) {
    const to = target.get(id) ?? pageMD(id)
    if (!used.has(to)) rest.push(link(file, to, IdeaDocs.escape(pages.get(id).title)))
  }
  if (!rest.length) return text
  if (block.type === 'text' && text === '関連する設計判断') return '**' + text + '**　' + rest.join(' / ')
  if (['code', 'map', 'table', 'columns', 'design', 'line'].includes(block.type)) {
    return (text ? text + '\n\n' : '') + '関連　' + rest.join(' / ')
  }
  return text + '（関連　' + rest.join(' / ') + '）'
}

export function publish(file, ids, pages) {
  const root = pages.get(ids[0])
  const rows = ['# ' + IdeaDocs.escape(root.title)]
  const adr = /^ADR\s*\/\s*([A-Z-]+)\s*·\s*(\d{2}-\d{2})$/.exec(root.tag)
  if (root.id.startsWith('uv2-adr')) {
    if (!adr) throw new Error(root.id + ' の判断ステータス・日付を確認してください')
    rows.push(adr[1].toLowerCase())
  }
  for (const id of ids) {
    const page = pages.get(id)
    if (chapters.includes(id)) {
      rows.push('---', '<a id="' + id + '"></a>')
    }
    const body = []
    IdeaDocs.renderBlocks(page, part => { if (part) body.push(part) },
      (b, text) => paragraph(file, page, pages, b, text))
    if (chapters.includes(id)) {
      // 章に含まれる図や関連情報も、対応する節の中から読めるようにする。
      const start = body.findIndex(s => s.startsWith('## '))
      const heading = start === -1 ? '## ' + IdeaDocs.escape(page.title) : body.splice(start, 1)[0]
      rows.push(heading)
    }
    rows.push(...body)
  }
  return IdeaDocs.finish('article-' + ids[0], rows)
}
