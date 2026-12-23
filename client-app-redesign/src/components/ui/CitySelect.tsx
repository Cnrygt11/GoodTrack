import { KeyboardEvent, useEffect, useId, useMemo, useRef, useState } from 'react';
import { ChevronDown, MapPin, X } from 'lucide-react';
import { useSettings } from '../../context/SettingsContext';
import useDismiss from '../../hooks/useDismiss';
import { TURKISH_PROVINCES } from '../../utils/constants';
import { foldText } from '../../utils/text';

interface CitySelectProps {
  id?: string;
  /** Seçili il ('' = seçim yok). */
  value: string;
  onSelect: (city: string) => void;
  /** Verilirse seçim, alanın sağındaki düğmeyle kaldırılabilir. */
  onClear?: () => void;
  /** Çoklu seçim: seçilen il alanda gösterilmez, alan yeni aramaya hazır kalır. */
  clearOnSelect?: boolean;
  placeholder: string;
  noMatchText: string;
}

/** Aranan metinle başlayan iller önce, içinde geçenler sonra gelir. */
function findProvinces(query: string): string[] {
  const text = foldText(query.trim());
  const position = (city: string) => foldText(city).indexOf(text);
  return TURKISH_PROVINCES.filter((city) => position(city) >= 0).sort(
    (a, b) => Number(position(a) > 0) - Number(position(b) > 0),
  );
}

/** 81 il için aramalı seçim. Aksansız ve küçük harfle yazılan adlar da eşleşir. */
export default function CitySelect({
  id,
  value,
  onSelect,
  onClear,
  clearOnSelect = false,
  placeholder,
  noMatchText,
}: CitySelectProps) {
  const { t } = useSettings();
  const listId = useId();
  const root = useRef<HTMLDivElement>(null);
  const list = useRef<HTMLUListElement>(null);
  const [isOpen, setIsOpen] = useState(false);
  const [query, setQuery] = useState('');
  const [highlighted, setHighlighted] = useState(0);
  const matches = useMemo(() => findProvinces(query), [query]);

  const open = () => {
    setIsOpen(true);
    setHighlighted(0);
  };

  const close = () => {
    setIsOpen(false);
    setQuery('');
  };

  const select = (city: string) => {
    onSelect(city);
    close();
  };

  /** Alandan çıkınca yazılan il kaybolmaz: adı tam yazıldıysa veya tek seçenek kaldıysa seçilir. */
  const leave = () => {
    const typed = foldText(query.trim());
    const exact = matches.find((city) => foldText(city) === typed);
    const city = exact ?? (matches.length === 1 ? matches[0] : undefined);
    if (typed && city && !clearOnSelect) select(city);
    else close();
  };

  // Telefonda boş yere dokunmak alandan çıkarmayabilir; liste yine de kapanmalı.
  useDismiss(isOpen, leave, root);

  useEffect(() => {
    list.current?.children[highlighted]?.scrollIntoView({ block: 'nearest' });
  }, [highlighted, isOpen]);

  const handleKeyDown = (e: KeyboardEvent<HTMLInputElement>) => {
    if (!isOpen) {
      if (e.key === 'ArrowDown' || e.key === 'Enter') {
        e.preventDefault();
        open();
      }
      return;
    }
    if (e.key === 'ArrowDown') {
      e.preventDefault();
      setHighlighted(Math.min(highlighted + 1, matches.length - 1));
    } else if (e.key === 'ArrowUp') {
      e.preventDefault();
      setHighlighted(Math.max(highlighted - 1, 0));
    } else if (e.key === 'Enter') {
      e.preventDefault();
      if (matches[highlighted]) select(matches[highlighted]);
    } else if (e.key === 'Escape') {
      e.stopPropagation(); // Yalnız liste kapansın; yazılan metin seçilmesin.
      close();
    }
  };

  const shownValue = clearOnSelect ? '' : value;

  return (
    <div className="city-select" ref={root}>
      <div className="form-group-with-icon city-select-input-wrap">
        <MapPin size={14} />
        <input
          id={id}
          type="text"
          role="combobox"
          aria-expanded={isOpen}
          aria-autocomplete="list"
          aria-controls={listId}
          aria-activedescendant={isOpen ? `${listId}-${highlighted}` : undefined}
          autoComplete="off"
          placeholder={shownValue || placeholder}
          value={isOpen ? query : shownValue}
          onFocus={open}
          onClick={open}
          onBlur={leave}
          onChange={(e) => {
            setQuery(e.target.value);
            open();
          }}
          onKeyDown={handleKeyDown}
        />
        {onClear && shownValue && !isOpen ? (
          <button
            type="button"
            className="city-select-clear"
            onClick={onClear}
            title={t('clearBtn')}
            aria-label={t('clearBtn')}
          >
            <X size={13} />
          </button>
        ) : (
          <ChevronDown size={14} className={`city-select-chevron${isOpen ? ' open' : ''}`} />
        )}
      </div>

      {isOpen && (
        <ul className="city-select-panel" id={listId} ref={list} role="listbox">
          {matches.length === 0 && <li className="city-select-empty">{noMatchText}</li>}
          {matches.map((city, index) => (
            <li
              key={city}
              id={`${listId}-${index}`}
              role="option"
              aria-selected={city === value}
              className={`city-select-option${index === highlighted ? ' highlighted' : ''}${city === value ? ' selected' : ''}`}
              onPointerDown={(e) => e.preventDefault()} // Alan odakta kalsın ki seçim çıkıştan önce işlensin.
              onClick={() => select(city)}
              onMouseEnter={() => setHighlighted(index)}
            >
              {city}
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
