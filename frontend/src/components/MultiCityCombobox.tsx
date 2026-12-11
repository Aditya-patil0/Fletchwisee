import React, { useEffect, useRef, useState } from 'react';
import { AnimatePresence, motion } from 'motion/react';
import { Check, Loader2, MapPin, Plus, Search, X } from 'lucide-react';
import {
  formatCitySubtitle,
  formatCityValue,
  POPULAR_CITIES,
  searchCitiesGlobal,
  type CityOption,
} from '../data/locations';

interface MultiCityComboboxProps {
  selectedCities: string[];
  onChange: (cities: string[]) => void;
  maxCities?: number;
  error?: boolean;
}

/**
 * City search that holds several picks, up to `maxCities`.
 * Typed text is sent to outside services; see `searchCitiesGlobal`.
 */
export function MultiCityCombobox({
  selectedCities,
  onChange,
  maxCities = 2,
  error = false,
}: MultiCityComboboxProps) {
  const [open, setOpen] = useState(false);
  const [query, setQuery] = useState('');
  const [results, setResults] = useState<CityOption[]>(POPULAR_CITIES.slice(0, 12));
  const [isSearching, setIsSearching] = useState(false);
  const [activeIndex, setActiveIndex] = useState(0);

  const containerRef = useRef<HTMLDivElement>(null);
  const inputRef = useRef<HTMLInputElement>(null);

  const isAtMax = selectedCities.length >= maxCities;

  useEffect(() => {
    if (!open) return;
    const handleOutside = (e: MouseEvent) => {
      if (containerRef.current && !containerRef.current.contains(e.target as Node)) {
        setOpen(false);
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
        setResults(POPULAR_CITIES.slice(0, 12));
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

  const addCityLabel = (label: string) => {
    const clean = label.trim();
    if (!clean) return;
    const alreadyExists = selectedCities.some(
      (c) => c.toLowerCase() === clean.toLowerCase()
    );
    if (alreadyExists) {
      setQuery('');
      setOpen(false);
      return;
    }
    if (selectedCities.length >= maxCities) return;

    const updated = [...selectedCities, clean];
    onChange(updated);
    setQuery('');
    if (updated.length >= maxCities) {
      setOpen(false);
    } else {
      inputRef.current?.focus();
    }
  };

  const removeCity = (cityLabel: string) => {
    onChange(selectedCities.filter((c) => c !== cityLabel));
  };

  const handleKeyDown = (e: React.KeyboardEvent<HTMLInputElement>) => {
    if (e.key === 'Escape') {
      setOpen(false);
      return;
    }
    if (!open && (e.key === 'ArrowDown' || e.key === 'Enter')) {
      setOpen(true);
      return;
    }
    if (e.key === 'ArrowDown') {
      e.preventDefault();
      setActiveIndex((prev) => Math.min(prev + 1, Math.max(results.length - 1, 0)));
    } else if (e.key === 'ArrowUp') {
      e.preventDefault();
      setActiveIndex((prev) => Math.max(prev - 1, 0));
    } else if (e.key === 'Enter' && open) {
      e.preventDefault();
      if (results[activeIndex]) {
        addCityLabel(formatCityValue(results[activeIndex]));
      } else if (query.trim()) {
        addCityLabel(query.trim());
      }
    }
  };

  return (
    <div ref={containerRef} className="space-y-2.5">
      {/* Selected city pills */}
      {selectedCities.length > 0 && (
        <div className="flex flex-wrap items-center gap-2">
          <AnimatePresence initial={false}>
            {selectedCities.map((city) => (
              <motion.span
                key={city}
                initial={{ opacity: 0, scale: 0.92 }}
                animate={{ opacity: 1, scale: 1 }}
                exit={{ opacity: 0, scale: 0.9 }}
                transition={{ duration: 0.14 }}
                className="inline-flex items-center gap-1.5 rounded-full bg-[#2563EB] px-3.5 py-1.5 text-[13px] font-semibold text-white shadow-[0_2px_8px_rgba(37,99,235,0.28)]"
              >
                <Check className="h-3.5 w-3.5 shrink-0 stroke-[2.5]" aria-hidden="true" />
                <span>{city}</span>
                <button
                  type="button"
                  onClick={() => removeCity(city)}
                  aria-label={`Remove ${city}`}
                  className="ml-0.5 flex h-4 w-4 cursor-pointer items-center justify-center rounded-full bg-white/20 text-white transition-colors hover:bg-white/35 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-white"
                >
                  <X className="h-3 w-3" />
                </button>
              </motion.span>
            ))}
          </AnimatePresence>
        </div>
      )}

      {/* Searchable global city/district/state input */}
      <div className="relative">
        <div
          className={`flex h-[44px] w-full items-center gap-2 rounded-[9px] border px-3.5 transition-all duration-150 ${
            isAtMax
              ? 'border-[#E5E8F0] bg-[#F5F7FA] text-[#8E95A6]'
              : error
                ? 'border-[#DC2626] bg-white ring-2 ring-[#DC2626]/15'
                : open
                  ? 'border-[#5B45F5] bg-white ring-2 ring-[#5B45F5]/15'
                  : 'border-[#D8DCE6] bg-white hover:border-[#BFC6D4]'
          }`}
        >
          <Search className="h-4 w-4 shrink-0 text-[#868D9F]" aria-hidden="true" />
          <input
            ref={inputRef}
            id="preferred-locations-search"
            type="text"
            disabled={isAtMax}
            role="combobox"
            aria-expanded={open && !isAtMax}
            aria-autocomplete="list"
            value={query}
            onFocus={() => {
              if (!isAtMax) setOpen(true);
            }}
            onChange={(e) => {
              setQuery(e.target.value);
              if (!open) setOpen(true);
            }}
            onKeyDown={handleKeyDown}
            placeholder={
              isAtMax
                ? `Maximum ${maxCities} cities selected — remove one to change`
                : `Search city, district, or state (${selectedCities.length}/${maxCities})...`
            }
            className="h-full w-full min-w-0 bg-transparent text-[13.5px] text-[#14171F] placeholder:text-[#9299A8] focus:outline-none disabled:cursor-not-allowed"
          />
          {isSearching && !isAtMax && (
            <Loader2 className="h-3.5 w-3.5 shrink-0 animate-spin text-[#5B45F5]" />
          )}
        </div>

        <AnimatePresence>
          {open && !isAtMax && (
            <motion.div
              initial={{ opacity: 0, y: 4 }}
              animate={{ opacity: 1, y: 0 }}
              exit={{ opacity: 0, y: 3 }}
              transition={{ duration: 0.12 }}
              role="listbox"
              className="absolute left-0 right-0 z-30 mt-1.5 max-h-[216px] overflow-y-auto rounded-[11px] border border-[#DFE3EC] bg-white py-1.5 shadow-[0_18px_40px_-12px_rgba(15,23,42,0.24)]"
            >
              {results.length > 0 ? (
                results.map((city, idx) => {
                  const displayValue = formatCityValue(city);
                  const subtitle = formatCitySubtitle(city);
                  const isPicked = selectedCities.some(
                    (c) => c.toLowerCase() === displayValue.toLowerCase()
                  );
                  const isHighlighted = idx === activeIndex;

                  return (
                    <button
                      key={city.id}
                      type="button"
                      role="option"
                      aria-selected={isPicked}
                      disabled={isPicked}
                      onMouseEnter={() => setActiveIndex(idx)}
                      onMouseDown={(e) => {
                        e.preventDefault();
                        addCityLabel(displayValue);
                      }}
                      className={`flex w-full cursor-pointer items-center gap-2.5 px-3.5 py-2 text-left transition-colors disabled:cursor-default disabled:opacity-55 ${
                        isHighlighted ? 'bg-[#F4F2FF]' : 'hover:bg-[#F8F9FC]'
                      }`}
                    >
                      <MapPin
                        className={`h-3.5 w-3.5 shrink-0 ${
                          isPicked || isHighlighted ? 'text-[#2563EB]' : 'text-[#8E95A6]'
                        }`}
                      />
                      <div className="min-w-0 flex-1">
                        <p className="truncate text-[13.5px] font-medium text-[#151821]">
                          {city.name}
                        </p>
                        {subtitle && (
                          <p className="truncate text-[11.5px] text-[#7A8193]">{subtitle}</p>
                        )}
                      </div>
                      {isPicked ? (
                        <Check className="h-3.5 w-3.5 shrink-0 text-[#2563EB]" />
                      ) : (
                        <Plus className="h-3.5 w-3.5 shrink-0 text-[#989FAC]" />
                      )}
                    </button>
                  );
                })
              ) : isSearching ? (
                <div className="flex items-center gap-2 px-3.5 py-3 text-[13px] text-[#7A8193]">
                  <Loader2 className="h-3.5 w-3.5 animate-spin text-[#5B45F5]" />
                  <span>Searching cities, districts &amp; states...</span>
                </div>
              ) : (
                <button
                  type="button"
                  onMouseDown={(e) => {
                    e.preventDefault();
                    if (query.trim()) addCityLabel(query.trim());
                  }}
                  className="flex w-full cursor-pointer items-center gap-2 px-3.5 py-2.5 text-left text-[13px] text-[#374151] hover:bg-[#F4F2FF]"
                >
                  <Plus className="h-3.5 w-3.5 text-[#2563EB]" />
                  <span>
                    Add <strong className="font-semibold text-[#111318]">&ldquo;{query.trim()}&rdquo;</strong>
                  </span>
                </button>
              )}
            </motion.div>
          )}
        </AnimatePresence>
      </div>
    </div>
  );
}
