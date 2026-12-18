interface ImportMetaEnv {
  /** 發佈版本號（例如 1.5.1），由 Docker 建置時的 APP_VERSION 傳入；開發時沒有值。 */
  readonly VITE_APP_VERSION?: string
}
