const RELEASES_URL = 'https://github.com/L-Law1iet/GuessName/releases'

/** 只接受 1.2.3 這類格式，其他值（包含沒有設定）一律視為開發版。 */
const version = /^\d+\.\d+\.\d+$/.test(import.meta.env.VITE_APP_VERSION ?? '')
  ? import.meta.env.VITE_APP_VERSION
  : null

/** 顯示目前版本；正式版會連到該版本的更新內容。 */
export function AppVersion() {
  if (!version) {
    return <span className="app-version">開發版</span>
  }

  return (
    <a
      className="app-version"
      href={`${RELEASES_URL}/tag/v${version}`}
      target="_blank"
      rel="noreferrer"
      title="查看這個版本的更新內容"
    >
      v{version}
    </a>
  )
}
