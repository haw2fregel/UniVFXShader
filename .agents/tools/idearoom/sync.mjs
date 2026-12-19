import { createHash } from 'node:crypto'
import { lstatSync, readFileSync, readdirSync, writeFileSync } from 'node:fs'
import { fileURLToPath } from 'node:url'
import { IdeaDocs } from './schema.mjs'
import { articles, publish, required } from './publish.mjs'

const root = fileURLToPath(new URL('../../../', import.meta.url))
const folder = 'docs/idearoom'
const manifest = '.agents/tools/idearoom/outputs.json'
const fail = message => { throw new Error(message) }
const digest = text => createHash('sha256').update(text.replace(/\r\n?/g, '\n')).digest('hex')

// 生成先は固定の文書パスか、正規化済みのページ ID に限定する。
function read(file) {
  const stat = lstatSync(file, { throwIfNoEntry: false })
  if (!stat) return null
  if (!stat.isFile() || stat.nlink !== 1 || stat.size > 8 * 1024 * 1024) {
    fail('通常のファイルを指定してください　' + file)
  }
  return new TextDecoder('utf-8', { fatal: true, ignoreBOM: true }).decode(readFileSync(file))
}

function verifyLinks(pages) {
  const registered = new Set(required)
  if (registered.size !== required.length) fail('生成先に同じページが複数登録されています')
  for (const id of required) {
    if (!pages.has(id)) fail('必須ページがありません　' + id)
  }
  for (const page of pages.values()) {
    if (/^uv2-(?:d|adr)\d+$/.test(page.id) && !registered.has(page.id)) {
      fail('判断記録または章の生成先を publish.mjs に登録してください　' + page.id)
    }
    const lookup = id => pages.get(id) ?? fail(page.id + ' の参照先がありません　' + id)
    const ancestors = new Set()
    for (let node = page; node.meta.parent; node = lookup(node.meta.parent)) {
      if (ancestors.has(node.id)) fail('親ページが循環しています　' + page.id)
      ancestors.add(node.id)
    }
    for (const b of page.blocks) {
      for (const id of b.links ?? []) lookup(id)
      const board = b.boardPage ? lookup(b.boardPage) : page
      if (b.center && !board.nodes.some(n => n.id === b.center)) fail(b.id + ' の中心カードがありません')
    }
  }
}

// 本文に管理用の行を加えず、前回の生成物を手編集から区別する。
function readHashes(text, outputs) {
  if (text === null) return {}
  const hashes = JSON.parse(text)
  if (!hashes || typeof hashes !== 'object' || Array.isArray(hashes) ||
    JSON.stringify(hashes, null, 2) + '\n' !== text.replace(/\r\n/g, '\n')) {
    fail('生成記録の形式を確認してください　' + manifest)
  }
  for (const [file, hash] of Object.entries(hashes)) {
    if (!outputs.has(file) || typeof hash !== 'string' || !/^[0-9a-f]{64}$/.test(hash)) {
      fail('生成記録のパスとハッシュを確認してください　' + file)
    }
  }
  return hashes
}

function run(mode) {
  if (!['check', 'render'].includes(mode) || process.argv.length !== 3) {
    fail('node .agents/tools/idearoom/sync.mjs check | render')
  }
  process.chdir(root)
  for (const dir of ['docs', folder, 'docs/decisions', '.agents', '.agents/tools', '.agents/tools/idearoom']) {
    if (!lstatSync(dir).isDirectory()) fail('通常のディレクトリが必要です　' + dir)
  }

  const pages = new Map()
  const outputs = new Map()
  const names = readdirSync(folder).sort()
  for (const name of names) {
    if (!name.endsWith('.idea.json')) continue
    const file = folder + '/' + name
    try {
      const raw = read(file)
      const doc = JSON.parse(raw)
      if (IdeaDocs.serialize(doc) !== raw) fail('IdeaRoom の正本形式と一致しません')
      const { page } = doc
      if (page.meta.project !== 'UniVFXShader 2.0') fail('対象外のプロジェクトです')
      if (page.id !== IdeaDocs.slug(page) || name !== page.id + '.idea.json') fail('ファイル名とページ ID が一致しません')
      if (pages.has(page.id)) fail('ページ ID が重複しています')
      pages.set(page.id, page)
      outputs.set(folder + '/' + page.id + '.md', IdeaDocs.markdown(doc))
    } catch (err) {
      fail(file + '　' + err.message)
    }
  }
  for (const name of names) {
    if (!outputs.has(folder + '/' + name) && !name.endsWith('.idea.json')) {
      fail('正本と生成 Markdown のみ配置してください　' + name)
    }
  }
  for (const name of readdirSync('docs/decisions')) {
    if (name.endsWith('.md') && !articles.has('docs/decisions/' + name)) {
      fail('判断記録の生成先を publish.mjs に登録してください　' + name)
    }
  }
  verifyLinks(pages)
  for (const [file, ids] of articles) outputs.set(file, publish(file, ids, pages))

  // 検証と出力先の確認が全部終わるまで、書き込みは行わない。
  const record = read(manifest)
  const hashes = readHashes(record, outputs)
  const next = {}
  const pending = []
  for (const [file, expected] of outputs) {
    next[file] = digest(expected)
    const previous = read(file)
    if (previous === expected) continue
    if (previous !== null && mode === 'render') {
      const key = articles.has(file) ? 'article-' + articles.get(file)[0] : file.slice(folder.length + 1, -3)
      const unchanged = Object.hasOwn(hashes, file)
        ? hashes[file] === digest(previous)
        : IdeaDocs.isGenerated(previous, key)
      if (!unchanged) fail('既存の変更を保護しました。差分を確認してください　' + file)
    }
    pending.push(file)
  }
  const nextRecord = JSON.stringify(next, null, 2) + '\n'
  if (mode === 'check' && (pending.length || record !== nextRecord)) {
    const stale = record === nextRecord ? pending : [...pending, manifest]
    fail('生成結果と一致しません。render で再生成してください。\n' + stale.join('\n'))
  }
  for (const file of pending) {
    writeFileSync(file, outputs.get(file))
    console.log(file)
  }
  if (record !== nextRecord) writeFileSync(manifest, nextRecord)
  console.log('検証済み　正本 ' + pages.size + ' 件、生成 Markdown ' + outputs.size + ' 件、更新 ' + pending.length + ' 件')
}

try {
  run(process.argv[2])
} catch (err) {
  console.error(err.message)
  process.exitCode = 1
}
