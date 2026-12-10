import React, { useEffect, useRef, useState } from 'react';
import { ChevronDown, Loader2, MapPin, Plus } from 'lucide-react';
import {
  formatCitySubtitle,
  formatCityValue,
  INDIAN_STATES,
  POPULAR_CITIES,
  searchCitiesGlobal,
  type CityOption,
} from '../data/locations';

interface CityComboboxProps {
  value: string;
  onChange: (city: string) => void;
  error?: boolean;
}

/**
 * City search box. An unlisted place can be added by hand with its state and district.
 * Typed text is sent to outside services; see `searchCitiesGlobal`.
 */
export function CityCombobox({ value, onChange, error = false }: CityComboboxProps) {
  const [open, setOpen] = useState(false);
  const [query, setQuery] = useState(value);
  const [results, setResults] = useState<CityOption[]>(POPULAR_CITIES.slice(0, 14));
  const [isSearching, setIsSearching] = useState(false);
  const [activeIndex, setActiveIndex] = useState(0);

  // Manual State + District fallback helper when an unlisted small town/village is typed
  const [showCustomLocation, setShowCustomLocation] = useState(false);
  const [customState, setCustomState] = useState('Maharashtra');
  const [customDistrict, setCustomDistrict] = useState('');

  const containerRef = useRef<HTMLDivElement>(null);
  const inputRef = useRef<HTMLInputElement>(null);

  // Follow outside changes to the selected city (adjusted during render, not in an effect).
  const [lastValue, setLastValue] = useState(value);
  if (value !== lastValue) {
    setLastValue(value);
    setQuery(value);
  }

  useEffect(() => {
    if (!open) return;
    const handleOutside = (e: MouseEvent) => {
      if (containerRef.current && !containerRef.current.contains(e.target as Node)) {
        setOpen(false);
        setShowCustomLocation(false);
      }
    };
    document.addEventListener('mousedown', handleOutside);
    return () => document.removeEventListener('mousedown', handleOutside);
  }, [open]);

  useEffect(() => {
    if (!open) return;

    const controller = new AbortController();
    const trimmed = query.trim();

    const timer = window.setTimeout(async () => {
      if (!trimmed) {
        setResults(POPULAR_CITIES.slice(0, 14));
        setIsSearching(false);
        setActiveIndex(0);
        return;
      }
      setIsSearching(true);
      const found = await searchCitiesGlobal(trimmed, controller.signal);
      if (!controller.signal.aborted) {
        setResults(found);
        setActiveIndex(0);
        setIsSearching(false);
      }
    }, trimmed ? 150 : 0);

    return () => {
      window.clearTimeout(timer);
      controller.abort();
    };
  }, [query, open]);

  const selectOption = (city: CityOption) => {
    const formatted = formatCityValue(city);
    onChange(formatted);
    setQuery(formatted);
    setOpen(false);
    setShowCustomLocation(false);
  };

  const applyCustomCity = () => {
    const town = query.trim();
    const parts = [town, customDistrict.trim(), customState.trim()].filter(Boolean);
    const uniqueParts = parts.filter(
      (part, i) => parts.findIndex((p) => p.toLowerCase() === part.toLowerCase()) === i
    );
    const formatted = uniqueParts.join(', ');
    if (!formatted) return;
    onChange(formatted);
    setQuery(formatted);
    setOpen(false);
    setShowCustomLocation(false);
    setCustomDistrict('');
  };

  const handleKeyDown = (e: React.KeyboardEvent<HTMLInputElement>) => {
    if (!open && (e.key === 'ArrowDown' || e.key === 'Enter')) {
      setOpen(true);
      return;
    }
    if (e.key === 'Escape') {
      setOpen(false);
      setShowCustomLocation(false);
      return;
    }
    if (showCustomLocation) return;

    if (e.key === 'ArrowDown') {
      e.preventDefault();
      setActiveIndex((prev) => Math.min(prev + 1, Math.max(results.length - 1, 0)));
    } else if (e.key === 'ArrowUp') {
      e.preventDefault();
      setActiveIndex((prev) => Math.max(prev - 1, 0));
    } else if (e.key === 'Enter' && open) {
      e.preventDefault();
      if (results[activeIndex]) {
        selectOption(results[activeIndex]);
      } else if (query.trim()) {
        setShowCustomLocation(true);
      }
    }
  };

  return (
    <div ref={containerRef} className="relative">
      <div
        className={`flex h-[44px] w-full items-center rounded-[9px] border bg-white px-3.5 transition-all ${
          error
            ? 'border-[#DC2626] ring-2 ring-[#DC2626]/15'
            : open
              ? 'border-[#5B45F5] ring-2 ring-[#5B45F5]/15'
              : 'border-[#D8DCE6] hover:border-[#BFC6D4]'
        }`}
      >
        <input
          ref={inputRef}
          id="current-city"
          type="text"
          role="combobox"
          aria-expanded={open}
          aria-autocomplete="list"
          aria-controls="city-search-listbox"
          value={query}
          onFocus={() => setOpen(true)}
          onChange={(e) => {
            setQuery(e.target.value);
            onChange(e.target.value);
            setShowCustomLocation(false);
            if (!open) setOpen(true);
          }}
          onKeyDown={handleKeyDown}
          placeholder="Search city, district, or state..."
          className="w-full bg-transparent text-[14px] text-[#14171F] placeholder:text-[#989EAC] focus:outline-none"
        />

        <button
          type="button"
          tabIndex={-1}
          onClick={() => {
            setOpen((prev) => !prev);
            inputRef.current?.focus();
          }}
          aria-label="Toggle city list"
          className="ml-1.5 flex h-6 w-6 shrink-0 cursor-pointer items-center justify-center text-[#788093] hover:text-[#14171F]"
        >
          {isSearching ? (
            <Loader2 className="h-3.5 w-3.5 animate-spin text-[#5B45F5]" />
          ) : (
            <ChevronDown
              className={`h-4 w-4 transition-transform duration-150 ${open ? 'rotate-180' : ''}`}
            />
          )}
        </button>
      </div>

      {open && (
        <div
          id="city-search-listbox"
          role="listbox"
          className="absolute left-0 right-0 z-30 mt-1.5 overflow-hidden rounded-[11px] border border-[#DFE3EC] bg-white shadow-[0_18px_40px_-12px_rgba(15,23,42,0.24)]"
        >
          {!showCustomLocation ? (
            <>
              <div className="max-h-[216px] overflow-y-auto py-1">
                {results.length > 0 ? (
                  results.map((city, idx) => {
                    const subtitle = formatCitySubtitle(city);
                    const isHighlighted = idx === activeIndex;
                    return (
                      <button
                        key={city.id}
                        type="button"
                        role="option"
                        aria-selected={value.toLowerCase() === formatCityValue(city).toLowerCase()}
                        onMouseEnter={() => setActiveIndex(idx)}
                        onMouseDown={(e) => {
                          e.preventDefault();
                          selectOption(city);
                        }}
                        className={`flex w-full cursor-pointer items-center gap-2.5 px-3.5 py-2 text-left transition-colors ${
                          isHighlighted ? 'bg-[#F4F2FF]' : 'hover:bg-[#F8F9FC]'
                        }`}
                      >
                        <MapPin
                          className={`h-3.5 w-3.5 shrink-0 ${
                            isHighlighted ? 'text-[#5B45F5]' : 'text-[#8E95A6]'
                          }`}
                        />
                        <div className="min-w-0 flex-1">
                          <div className="flex items-center gap-1.5">
                            <p className="truncate text-[13.5px] font-medium text-[#151821]">
                              {city.name}
                            </p>
                            {city.kind && (
                              <span className="shrink-0 text-[10.5px] font-medium text-[#8C93A6]">
                                · {city.kind}
                              </span>
                            )}
                          </div>
                          {subtitle && (
                            <p className="truncate text-[11.5px] text-[#7A8193]">{subtitle}</p>
                          )}
                        </div>
                      </button>
                    );
                  })
                ) : isSearching ? (
                  <div className="flex items-center gap-2 px-3.5 py-3 text-[13px] text-[#7A8193]">
                    <Loader2 className="h-3.5 w-3.5 animate-spin text-[#5B45F5]" />
                    <span>Searching cities, districts &amp; states...</span>
                  </div>
                ) : (
                  <p className="px-3.5 py-2.5 text-[12.5px] text-[#7A8193]">
                    No exact match found for &ldquo;{query.trim()}&rdquo;.
                  </p>
                )}
              </div>

              {/* Explicit State + District Fallback Option */}
              {query.trim().length >= 2 && (
                <div className="border-t border-[#ECEEF4] bg-[#FAFBFD] px-3 py-2">
                  <button
                    type="button"
                    onMouseDown={(e) => {
                      e.preventDefault();
                      setShowCustomLocation(true);
                    }}
                    className="flex w-full cursor-pointer items-center gap-1.5 text-left text-[12px] font-semibold text-[#4F46E5] hover:text-[#3B32C9]"
                  >
                    <Plus className="h-3.5 w-3.5 shrink-0" />
                    <span className="truncate">
                      Not listed? Add &ldquo;{query.trim()}&rdquo; with State &amp; District
                    </span>
                  </button>
                </div>
              )}
            </>
          ) : (
            /* Custom City + State + District Precision Picker */
            <div className="space-y-2.5 p-3">
              <div className="flex items-center justify-between gap-2">
                <p className="text-[12px] font-semibold text-[#1B1F2A]">
                  Specify State &amp; District
                </p>
                <button
                  type="button"
                  onClick={() => setShowCustomLocation(false)}
                  className="cursor-pointer text-[11.5px] font-medium text-[#6B7284] hover:text-[#111318]"
                >
                  Back
                </button>
              </div>

              <div>
                <label className="mb-1 block text-[11px] font-medium text-[#646A7A]">State</label>
                <select
                  value={customState}
                  onChange={(e) => setCustomState(e.target.value)}
                  className="h-[36px] w-full rounded-[8px] border border-[#D8DCE6] bg-white px-2.5 text-[13px] text-[#14171F] focus:border-[#5B45F5] focus:outline-none"
                >
                  {INDIAN_STATES.map((st) => (
                    <option key={st} value={st}>
                      {st}
                    </option>
                  ))}
                  <option value="Outside India">Outside India</option>
                </select>
              </div>

              <div>
                <label className="mb-1 block text-[11px] font-medium text-[#646A7A]">
                  District (optional)
                </label>
                <input
                  type="text"
                  value={customDistrict}
                  onChange={(e) => setCustomDistrict(e.target.value)}
                  placeholder="e.g. Satara, Sangli, Pune..."
                  className="h-[36px] w-full rounded-[8px] border border-[#D8DCE6] bg-white px-2.5 text-[13px] text-[#14171F] placeholder:text-[#989EAC] focus:border-[#5B45F5] focus:outline-none"
                />
              </div>

              <button
                type="button"
                onClick={applyCustomCity}
                className="flex h-[36px] w-full cursor-pointer items-center justify-center rounded-[8px] bg-[#2563EB] text-[12.5px] font-semibold text-white transition-colors hover:bg-[#1D4ED8]"
              >
                Use {query.trim() || customDistrict || customState}
              </button>
            </div>
          )}
        </div>
      )}
    </div>
  );
}
