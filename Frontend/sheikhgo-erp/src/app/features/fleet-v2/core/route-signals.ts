import { Signal, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute } from '@angular/router';
import { map } from 'rxjs';

/*
 * The ERP router does not enable component-input binding, so fleet-v2 pages read
 * :params, ?query and route data through these signals instead of input().
 * Call them in a field initializer (injection context).
 */
export function routeParam(name: string): Signal<string | undefined> {
  const route = inject(ActivatedRoute);
  return toSignal(route.paramMap.pipe(map((p) => p.get(name) ?? undefined)), { initialValue: route.snapshot.paramMap.get(name) ?? undefined });
}

export function queryParam(name: string): Signal<string | undefined> {
  const route = inject(ActivatedRoute);
  return toSignal(route.queryParamMap.pipe(map((p) => p.get(name) ?? undefined)), { initialValue: route.snapshot.queryParamMap.get(name) ?? undefined });
}

export function routeData<T>(name: string, fallback: T): Signal<T> {
  const route = inject(ActivatedRoute);
  return toSignal(route.data.pipe(map((d) => (d[name] as T | undefined) ?? fallback)), { initialValue: (route.snapshot.data[name] as T | undefined) ?? fallback });
}
