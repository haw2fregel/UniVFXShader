import { test } from 'node:test'
import assert from 'node:assert/strict'
import { spawnSync } from 'node:child_process'
import { cpSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { fileURLToPath } from 'node:url'

const root = fileURLToPath(new URL('../../../', import.meta.url))
const tools = '.agents/tools/idearoom'
const pages = 'docs/idearoom/'
const json = pages + 'uv2-d1.idea.json'
const md = pages + 'uv2-d1.md'

// 生成先はすべてテストごとに隔離する。リポジトリのファイルは変更しない。
function fixture(t) {
  const dir = mkdtempSync(join(tmpdir(), 'univfx-docs-'))
  t.after(() => rmSync(dir, { recursive: true, force: true }))
  const path = file => join(dir, file)
  for (const file of [tools, pages]) cpSync(join(root, file), path(file), { recursive: true })
  mkdirSync(path('docs/decisions'))
  const read = file => readFileSync(path(file), 'utf8')
  const write = (file, text) => writeFileSync(path(file), text)
  function run(mode, error) {
    const r = spawnSync(process.execPath, [path(tools + '/sync.mjs'), mode], { encoding: 'utf8' })
    assert.equal(r.status, error ? 1 : 0, r.stderr || r.stdout)
    if (error) assert.match(r.stderr, error)
    return r.stdout
  }
  function change(edit) {
    const doc = JSON.parse(read(json))
    edit(doc.page)
    write(json, JSON.stringify(doc, null, 2) + '\n')
  }
  run('render')
  return { path, read, write, run, change }
}

test('本文の変更が標準出力と既存パスに反映され、再生成しても変化しない', t => {
  const f = fixture(t)
  f.run('check')
  const previous = f.read(md)
  f.change(p => p.blocks.push({ id: 'test-b', type: 'text', text: '本文テスト <b> & [link](x)' }))
  f.run('check', /DESIGN\.md/)
  assert.equal(f.read(md), previous)
  f.run('render')
  for (const file of [md, 'DESIGN.md']) {
    assert.match(f.read(file), /本文テスト &lt;b&gt; &amp;/)
    assert.ok(!f.read(file).includes('[link](x)'))
  }
  assert.match(f.run('render'), /更新 0 件/)
  f.run('check')
})

test('手編集した標準出力・既存パスを上書きしない。失敗時に他のファイルも変更しない', t => {
  const f = fixture(t)
  const before = f.read(md)
  f.change(p => { p.title += 'テスト' })
  for (const file of ['DESIGN.md', md]) {
    const saved = f.read(file)
    f.write(file, saved + '手編集\n')
    f.run('check', /一致しません/)
    f.run('render', /変更を保護/)
    assert.equal(f.read(file), saved + '手編集\n')
    if (file !== md) assert.equal(f.read(md), before)
    f.write(file, saved)
  }
})

test('親の循環・本文リンク切れ・ボードの参照切れを拒否する', t => {
  const f = fixture(t)
  const saved = f.read(json)
  f.change(p => { p.meta.parent = 'uv2-d2' })
  const second = pages + 'uv2-d2.idea.json'
  const doc = JSON.parse(f.read(second))
  doc.page.meta.parent = 'uv2-d1'
  f.write(second, JSON.stringify(doc, null, 2) + '\n')
  f.run('check', /循環/)
  f.write(json, saved)
  f.change(p => p.blocks.push({ id: 'test-link', type: 'text', text: '参照', links: ['missing'] }))
  f.run('check', /参照先/)
  f.write(json, saved)
  f.change(p => p.blocks.push({ id: 'test-map', type: 'map', text: '', boardPage: 'uv2-d2', center: 'missing' }))
  f.run('check', /中心カード/)
})

test('不明なキー、余分なファイル、必須ページの欠落を拒否する', t => {
  const f = fixture(t)
  const saved = f.read(json)
  f.change(p => { p.unexpected = true })
  f.run('check', /正本形式/)
  f.write(json, saved)
  const file = pages + 'uv2-d1.fake.json'
  f.write(file, '{}')
  f.run('check', /のみ配置/)
  rmSync(f.path(file))
  const article = 'docs/decisions/9999-unregistered.md'
  f.write(article, 'test')
  f.run('check', /生成先/)
  rmSync(f.path(article))
  rmSync(f.path(json))
  rmSync(f.path(md))
  f.run('check', /必須ページ/)
})
