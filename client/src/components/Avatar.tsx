/** 以暱稱首字作為頭像，顏色由玩家 ID 決定，因此每個人看到的都一致。 */
export function Avatar({ playerId, nickname }: { playerId: string; nickname: string }) {
  const hue = parseInt(playerId.slice(0, 4), 16) % 360
  return (
    <div className="avatar" style={{ backgroundColor: `hsl(${hue} 45% 75%)` }} aria-hidden="true">
      {[...nickname][0]}
    </div>
  )
}
