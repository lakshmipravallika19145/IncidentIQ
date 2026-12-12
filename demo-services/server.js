// Tiny stand-in for four microservices, used to demo IncidentIQ.
// GET  /{service}/health        -> behaviour depends on the service mode
// POST /{service}/mode/{mode}   -> normal | slow | error | down
// Dependencies: auth and payment depend on database; orders depends on auth and payment,
// so an unhealthy upstream makes its dependents fail too (a realistic cascading outage).
const http = require('http')

const modes = { database: 'normal', auth: 'normal', payment: 'normal', orders: 'normal' }
const dependsOn = { database: [], auth: ['database'], payment: ['database'], orders: ['auth', 'payment'] }
const MODES = ['normal', 'slow', 'error', 'down']

const effectiveMode = (service, seen = new Set()) => {
  if (seen.has(service)) return 'normal'
  seen.add(service)
  if (modes[service] !== 'normal') return modes[service]
  for (const dep of dependsOn[service]) {
    const m = effectiveMode(dep, seen)
    if (m === 'error' || m === 'down') return 'down'
  }
  return 'normal'
}

const cors = {
  'Access-Control-Allow-Origin': '*',
  'Access-Control-Allow-Methods': 'GET,POST,OPTIONS',
  'Access-Control-Allow-Headers': 'Content-Type',
}

http.createServer((req, res) => {
  if (req.method === 'OPTIONS') { res.writeHead(204, cors); return res.end() }
  const [, service, action, mode] = req.url.split('?')[0].split('/')
  if (!(service in modes)) { res.writeHead(404, cors); return res.end() }

  if (action === 'mode' && req.method === 'POST' && MODES.includes(mode)) {
    modes[service] = mode
    res.writeHead(200, cors)
    return res.end('ok')
  }
  if (action === 'status') {
    res.writeHead(200, { ...cors, 'Content-Type': 'application/json' })
    return res.end(JSON.stringify(modes))
  }

  const m = effectiveMode(service)
  setTimeout(() => {
    res.writeHead(m === 'error' ? 500 : m === 'down' ? 503 : 200, { ...cors, 'Content-Type': 'application/json' })
    res.end(JSON.stringify({ service, mode: m }))
  }, m === 'slow' ? 3000 : 0)
}).listen(8090, '0.0.0.0', () => console.log('demo services listening on :8090'))
