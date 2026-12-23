/** Aramada büyük-küçük harf ve aksan farkını yok sayar: "İSTANBUL", "istanbul" ve "ıstanbul" aynıdır. */
export function foldText(text: string): string {
  return text
    .toLocaleLowerCase('tr-TR')
    .normalize('NFD')
    .replace(/\p{M}/gu, '')
    .replaceAll('ı', 'i');
}
