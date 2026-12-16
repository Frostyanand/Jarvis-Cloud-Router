import crypto from 'crypto';
import fs from 'fs';
import path from 'path';
import { fileURLToPath } from 'url';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const MOD_ROOT = path.resolve(__dirname, '..');
const FREE_ROOT = path.join(MOD_ROOT, 'freellmapi');
const TIERS_PATH = path.join(MOD_ROOT, 'config', 'cloud_tiers.json');
const ENV_PATH = path.join(FREE_ROOT, '.env');
const CLIENT_CFG_PATH = path.join(MOD_ROOT, 'config', 'freellmapi_client.json');
const DB_PATH = path.join(FREE_ROOT, 'server', 'data', 'freeapi.db');

function ensureEnv() {
  let encKey = '';
  let existing = '';
  if (fs.existsSync(ENV_PATH)) {
    existing = fs.readFileSync(ENV_PATH, 'utf8');
    const m = existing.match(/^ENCRYPTION_KEY=([0-9a-fA-F]{64})/m);
    if (m) encKey = m[1];
  }
  if (!encKey) encKey = crypto.randomBytes(32).toString('hex');

  if (!fs.existsSync(ENV_PATH)) {
    const content = [
      `PORT=3001`,
      `HOST=127.0.0.1`,
      `NODE_ENV=production`,
      `ENCRYPTION_KEY=${encKey}`,
      `FREEAPI_DB_PATH=${DB_PATH.replace(/\\/g, '/')}`,
      `CUSTOM_MODEL_SYNC_INTERVAL_MS=0`,
      `PROVIDER_TIMEOUT_NVIDIA=300000`,
      `PROVIDER_TIMEOUT_GOOGLE=300000`,
      `PROVIDER_STREAM_STALL_TIMEOUT_MS=90000`,
      `FREELLMAPI_COMPRESSION=off`,
      ''
    ].join('\n');
    fs.writeFileSync(ENV_PATH, content, 'utf8');
  }
  process.env.ENCRYPTION_KEY = encKey;
  process.env.PORT = process.env.PORT || '3001';
  process.env.HOST = process.env.HOST || '127.0.0.1';
  process.env.NODE_ENV = 'production';
  process.env.FREEAPI_DB_PATH = DB_PATH;
  process.env.FREEAPI_ENV_PATH = ENV_PATH;
}

function mapPlatform(k) {
  const grp = (k.group_name || '').trim().toLowerCase();
  const prov = (k.provider || '').trim().toLowerCase();
  const bu = (k.base_url || '').trim().toLowerCase();
  if (prov === 'gemini' || bu.includes('generativelanguage.googleapis.com')) return { platform: 'google', isCustom: false };
  if (prov === 'nvidia-nim' || bu.includes('integrate.api.nvidia.com')) return { platform: 'nvidia', isCustom: false };
  if (prov === 'groq' || bu.includes('api.groq.com')) return { platform: 'groq', isCustom: false };
  if (bu.includes('openrouter.ai')) return { platform: 'openrouter', isCustom: false };
  if (bu.includes('router.requesty.ai')) return { platform: 'requesty', isCustom: false };
  if (bu.includes('api.z.ai')) return { platform: 'zhipu', isCustom: false };
  if (bu.includes('api.cohere.ai')) return { platform: 'cohere', isCustom: false };
  // All custom / account-scoped gateways (Cloudflare raw token URL, Vaaya, Kilo Code gateway, Runcrate, Vercel, Gonka, Bee, Ax Forge, Jina, Nous)
  return { platform: 'custom', isCustom: true, groupLabel: (k.group_name || k.provider || grp || 'Custom').trim() };
}

function normalizeBaseUrl(u) {
  return (u || '').trim().replace(/\/+$/, '');
}

async function main() {
  if (!fs.existsSync(TIERS_PATH)) {
    console.log(`[seed-freellmapi] No ${TIERS_PATH} found yet; initializing blank FreeLLMAPI database + MCP key only.`);
  }
  ensureEnv();

  const { initDb, getUnifiedApiKey, setSetting } = await import('../freellmapi/server/dist/db/index.js');
  const { encrypt } = await import('../freellmapi/server/dist/lib/crypto.js');

  const db = initDb(DB_PATH);
  setSetting('enable_mcp', '1');
  setSetting('routing_strategy', 'priority');
  setSetting('key_selection_strategy', 'auto');

  const unifiedKey = getUnifiedApiKey();
  const clientDir = path.dirname(CLIENT_CFG_PATH);
  if (!fs.existsSync(clientDir)) fs.mkdirSync(clientDir, { recursive: true });
  fs.writeFileSync(CLIENT_CFG_PATH, JSON.stringify({ url: 'http://127.0.0.1:3001', api_key: unifiedKey }, null, 2), 'utf8');

  if (!fs.existsSync(TIERS_PATH)) {
    console.log('[seed-freellmapi] Initialized DB, enabled MCP, wrote freellmapi_client.json.');
    db.close();
    return;
  }

  const rawCfg = JSON.parse(fs.readFileSync(TIERS_PATH, 'utf8'));
  const keys = Array.isArray(rawCfg.keys) ? rawCfg.keys : [];
  const tiers = Array.isArray(rawCfg.tiers) ? rawCfg.tiers : [];

  const keyInfoById = new Map();
  let keysSeeded = 0;
  let modelsSeeded = 0;
  let embeddingsSeeded = 0;
  let mediaSeeded = 0;

  const findBuiltInKey = db.prepare('SELECT id FROM api_keys WHERE platform = ? AND label = ? AND base_url IS NULL');
  const findCustomKey = db.prepare('SELECT id FROM api_keys WHERE platform = ? AND label = ? AND base_url = ?');
  const updateKeyStmt = db.prepare('UPDATE api_keys SET encrypted_key = ?, iv = ?, auth_tag = ?, enabled = ?, group_label = ? WHERE id = ?');
  const insertKeyStmt = db.prepare(`
    INSERT INTO api_keys (platform, label, encrypted_key, iv, auth_tag, status, enabled, base_url, group_label)
    VALUES (?, ?, ?, ?, ?, 'unknown', ?, ?, ?)
  `);

  for (const k of keys) {
    const apiKeyVal = (k.api_key || '').trim();
    if (!apiKeyVal) {
      // Skip empty placeholder keys so they don't emit invalid-key noise
      continue;
    }
    const mapped = mapPlatform(k);
    const baseUrl = mapped.isCustom ? normalizeBaseUrl(k.base_url) : null;
    const label = (k.label || k.id || mapped.platform).trim();
    const enabledInt = k.enabled === false ? 0 : 1;
    const enc = encrypt(apiKeyVal);

    let dbKeyId;
    const existingRow = mapped.isCustom
      ? findCustomKey.get('custom', label, baseUrl)
      : findBuiltInKey.get(mapped.platform, label);

    if (existingRow) {
      dbKeyId = existingRow.id;
      updateKeyStmt.run(enc.encrypted, enc.iv, enc.authTag, enabledInt, mapped.groupLabel || null, dbKeyId);
    } else {
      const res = insertKeyStmt.run(mapped.platform, label, enc.encrypted, enc.iv, enc.authTag, enabledInt, baseUrl, mapped.groupLabel || null);
      dbKeyId = Number(res.lastInsertRowid);
    }
    keyInfoById.set(k.id, { ...mapped, baseUrl: baseUrl || '', dbKeyId, enabledInt });
    keysSeeded++;
  }

  // Upsert models preserving cloud_tiers priority
  const defaultProfile = db.prepare("SELECT id FROM profiles WHERE type = 'default' ORDER BY id LIMIT 1").get();
  const findModel = db.prepare('SELECT id FROM models WHERE platform = ? AND model_id = ? AND endpoint_scope = ?');
  const upsertModelStmt = db.prepare(`
    INSERT INTO models (
      platform, model_id, display_name, intelligence_rank, speed_rank, size_label,
      context_window, enabled, supports_vision, key_id, supports_tools, source, endpoint_scope
    ) VALUES (?, ?, ?, ?, ?, '', ?, ?, ?, ?, 1, 'user', ?)
    ON CONFLICT(platform, model_id, endpoint_scope) DO UPDATE SET
      display_name = excluded.display_name,
      context_window = excluded.context_window,
      enabled = excluded.enabled,
      supports_vision = excluded.supports_vision,
      key_id = COALESCE(models.key_id, excluded.key_id),
      source = 'user'
  `);
  const upsertFallback = db.prepare(`
    INSERT INTO fallback_config (model_db_id, priority, enabled) VALUES (?, ?, ?)
    ON CONFLICT(model_db_id) DO UPDATE SET priority = excluded.priority, enabled = excluded.enabled
  `);
  const upsertProfileModel = db.prepare(`
    INSERT INTO profile_models (profile_id, model_db_id, priority, enabled) VALUES (?, ?, ?, ?)
    ON CONFLICT(profile_id, model_db_id) DO UPDATE SET priority = excluded.priority, enabled = excluded.enabled
  `);

  const upsertEmbed = db.prepare(`
    INSERT INTO embedding_models (family, platform, model_id, display_name, dimensions, max_input_tokens, priority, enabled, quota_label, key_id, source)
    VALUES (?, ?, ?, ?, ?, ?, ?, ?, '', ?, 'user')
    ON CONFLICT(platform, model_id) DO UPDATE SET
      enabled = excluded.enabled,
      max_input_tokens = excluded.max_input_tokens,
      key_id = COALESCE(embedding_models.key_id, excluded.key_id),
      source = 'user'
  `);

  const upsertMedia = db.prepare(`
    INSERT INTO media_models (platform, model_id, display_name, modality, priority, enabled, quota_label, key_id, endpoint_scope, source)
    VALUES (?, ?, ?, ?, ?, ?, '', ?, ?, 'user')
    ON CONFLICT(platform, model_id, endpoint_scope) DO UPDATE SET
      modality = excluded.modality,
      enabled = excluded.enabled,
      key_id = COALESCE(media_models.key_id, excluded.key_id),
      source = 'user'
  `);

  const seenChat = new Set();
  let rankIdx = 1;

  for (const t of tiers) {
    const kMeta = keyInfoById.get(t.key_id);
    if (!kMeta) continue;
    const plat = kMeta.platform;
    const scope = kMeta.isCustom ? kMeta.baseUrl : '';
    const mType = (t.model_type || 'general').toLowerCase();
    const suits = Array.isArray(t.suitability) ? t.suitability.map(s => String(s).toLowerCase()) : [];
    const enabled = (t.enabled !== false && kMeta.enabledInt === 1) ? 1 : 0;
    const dispName = (t.name || t.model || '').trim();
    const inMods = Array.isArray(t.input_modalities) ? t.input_modalities : ['text'];
    const supportsVision = inMods.includes('image') ? 1 : 0;
    const ctxWin = Number(t.context_limit) || 128000;

    if (mType === 'embeddings' || (suits.includes('embeddings') && !suits.includes('chat') && !suits.includes('coding') && !suits.includes('rerank'))) {
      const fam = (t.model || '').split('/').pop().toLowerCase();
      upsertEmbed.run(fam, plat, t.model, dispName, 1024, ctxWin, rankIdx++, enabled, plat === 'custom' ? kMeta.dbKeyId : null);
      embeddingsSeeded++;
      continue;
    }

    if (mType === 'rerank' || suits.includes('rerank')) {
      // Cohere rerank is native to cohere platform; custom endpoints expose ${baseUrl}/rerank via proxy
      mediaSeeded++;
      upsertMedia.run(plat, t.model, dispName, 'decision', rankIdx++, enabled, plat === 'custom' ? kMeta.dbKeyId : null, scope);
      continue;
    }

    if (mType === 'audio' || suits.includes('tts') || suits.includes('transcription')) {
      const isStt = suits.includes('transcription') && !suits.includes('tts');
      const modality = isStt ? 'transcription' : 'audio';
      // Custom or groq support media_models directly in FreeLLMAPI
      upsertMedia.run(plat, t.model, dispName, modality, rankIdx++, enabled, plat === 'custom' ? kMeta.dbKeyId : null, scope);
      mediaSeeded++;
      continue;
    }

    if (mType === 'video' || suits.includes('video')) {
      upsertMedia.run(plat, t.model, dispName, 'video', rankIdx++, enabled, plat === 'custom' ? kMeta.dbKeyId : null, scope);
      mediaSeeded++;
      continue;
    }

    // Chat / Coding / General model
    const dedupKey = `${plat}::${t.model}::${scope}`;
    if (seenChat.has(dedupKey)) continue;
    seenChat.add(dedupKey);

    const pIdx = rankIdx++;
    const intelRank = Math.max(1, Math.min(100, pIdx));
    const speedRank = t.thinking_enabled ? Math.min(100, pIdx + 20) : Math.max(1, pIdx);
    upsertModelStmt.run(plat, t.model, dispName, intelRank, speedRank, ctxWin, enabled, supportsVision, kMeta.isCustom ? kMeta.dbKeyId : null, scope);
    const row = findModel.get(plat, t.model, scope);
    if (row) {
      upsertFallback.run(row.id, pIdx, enabled);
      if (defaultProfile) upsertProfileModel.run(defaultProfile.id, row.id, pIdx, enabled);
    }
    modelsSeeded++;
  }

  // Enable Cohere embed-v4.0 if cohere key is present
  const hasCohere = Array.from(keyInfoById.values()).some(v => v.platform === 'cohere' && v.enabledInt === 1);
  if (hasCohere) {
    db.prepare("UPDATE embedding_models SET enabled = 1 WHERE platform = 'cohere' AND model_id = 'embed-v4.0'").run();
  }

  db.close();
  console.log(`[seed-freellmapi] Seeded ${keysSeeded} keys, ${modelsSeeded} chat models, ${embeddingsSeeded} embeddings, ${mediaSeeded} audio/media entries. MCP enabled.`);
}

main().catch((err) => {
  console.error('[seed-freellmapi] Error:', err);
  process.exit(1);
});
