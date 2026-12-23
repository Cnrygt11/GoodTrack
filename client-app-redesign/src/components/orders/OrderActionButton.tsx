import type { ComponentProps } from 'react';

interface OrderActionButtonProps extends ComponentProps<'button'> {
  /** İşlemin anlamı; düğmenin rengi buna göre seçilir. */
  kind: 'start' | 'correct' | 'deliver' | 'defective' | 'missing' | 'ship' | 'plain';
  /** Tek başına duran düğme satırı doldurur. */
  isWide?: boolean;
}

/** Sipariş kartının altındaki işlem düğmesi; satıcı ve üretici kartları aynı düğmeyi kullanır. */
export default function OrderActionButton({
  kind,
  isWide = false,
  ...props
}: OrderActionButtonProps) {
  return (
    <button
      type="button"
      {...props}
      className={`action-btn action-btn--${kind}${isWide ? ' action-btn--wide' : ''}`}
    />
  );
}
