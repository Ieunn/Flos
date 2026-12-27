import { spawn } from 'node:child_process'
import { createReadStream, statSync } from 'node:fs'
import { createServer } from 'node:http'
import { extname, join } from 'node:path'
import { parseArgs } from 'node:util'
import { local, workspace } from './project.mjs'
import pkg from '../package.json' with { type: 'json' }

const types = {
  '.html': 'text/html; charset=utf-8', '.js': 'text/javascript', '.css': 'text/css', '.svg': 'image/svg+xml',
  '.json': 'application/json', '.wasm': 'application/wasm', '.png': 'image/png', '.jpg': 'image/jpeg',
  '.webp': 'image/webp', '.ico': 'image/x-icon', '.woff2': 'font/woff2', '.ogg': 'audio/ogg',
  '.mp4': 'video/mp4', '.webm': 'video/webm', '.mp3': 'audio/mpeg',
}

function sendFile(res, file, type = types[extname(file)]) {
  const stat = statSync(file)
  if (!stat.isFile()) throw Error('Missing file')
  res.setHeader('Content-Type', type || 'application/octet-stream')
  const range = res.req.headers.range?.match(/^bytes=(\d+)-(\d*)$/)
  const start = Number(range?.[1] || 0)
  const end = Math.min(Number(range?.[2] || stat.size - 1), stat.size - 1)
  if (range && start > end) return res.writeHead(416).end()
  if (range) res.writeHead(206, { 'Content-Range': `bytes ${start}-${end}/${stat.size}`, 'Content-Length': end - start + 1 })
  else res.setHeader('Content-Length', stat.size)
  if (!stat.size || res.req.method === 'HEAD') return res.end()
  const stream = createReadStream(file, { start, end })
  stream.on('error', () => res.destroy()).pipe(res)
  res.on('close', () => stream.destroy())
}

async function serve(port, handler, unref = false) {
  const server = createServer(async (req, res) => {
    if (req.headers.host !== host) return res.writeHead(403).end()
    res.setHeader('Cache-Control', 'no-store')
    res.setHeader('X-Content-Type-Options', 'nosniff')
    res.setHeader('Accept-Ranges', 'bytes')
    try {
      await handler(req, res, new URL(req.url, 'http://' + host))
    } catch (error) {
      if (res.headersSent) return res.destroy()
      res.writeHead(req.method === 'POST' ? 400 : 404, { 'Content-Type': 'text/plain; charset=utf-8' })
      res.end(error.message)
    }
  })
  await new Promise((resolve, reject) => server.once('error', reject).listen(port, '127.0.0.1', resolve))
  const host = '127.0.0.1:' + server.address().port
  if (unref) server.unref()
  return 'http://' + host
}

function open(url) {
  const [bin, ...args] = process.platform === 'win32' ? ['rundll32', 'url.dll,FileProtocolHandler']
    : [process.platform === 'darwin' ? 'open' : 'xdg-open']
  spawn(bin, [...args, url], { windowsHide: true, detached: true, stdio: 'ignore' }).on('error', console.error).unref()
}

export async function start(args) {
  const { values } = parseArgs({ args, options: {
    port: { type: 'string', default: '0' }, config: { type: 'string', default: 'flos.studio.json' },
    'no-open': { type: 'boolean' }, help: { type: 'boolean', short: 'h' },
  } })
  if (values.help) return console.log('flos studio [--config file] [--port number] [--no-open]')
  const project = workspace(values.config)
  // A playable export has its own origin and cannot call the editor API.
  const game = await serve(0, (req, res, url) => {
    const { base, home } = project.game()
    const path = decodeURIComponent(url.pathname.slice(1)) || home
    res.setHeader('Cross-Origin-Opener-Policy', 'same-origin')
    res.setHeader('Cross-Origin-Embedder-Policy', 'require-corp')
    sendFile(res, local(path, base))
  }, true)
  const app = await serve(Number(values.port), async (req, res, url) => {
    const path = url.pathname.slice(1) || 'index.html'
    res.setHeader('Content-Security-Policy', `default-src 'self'; img-src 'self' data:; frame-src ${game}; frame-ancestors 'none'; object-src 'none'; base-uri 'none'`)
    if (req.method === 'POST') {
      if (req.headers.origin !== app || req.headers['content-type'] !== 'application/json') return res.writeHead(403).end()
      const chunks = []
      for await (const chunk of req) chunks.push(chunk)
      const value = await project.request(path, JSON.parse(Buffer.concat(chunks)))
      res.setHeader('Content-Type', 'application/json')
      return res.end(JSON.stringify(path === 'load' ? { ...value, game, version: pkg.version } : value))
    }
    if (path === 'media') {
      const file = url.searchParams.get('file')
      if (project.media.has(file)) return sendFile(res, local(file), project.media.get(file))
    }
    if (/^[\w-]+\.(js|html|css|json|svg)$/.test(path)) return sendFile(res, join(import.meta.dirname, path))
    res.writeHead(404).end()
  })
  console.log(`Flos Studio  ${app}  ·  Ctrl+C to stop`)
  if (!values['no-open']) open(app)
}
