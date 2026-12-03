/*
 * Exportacion a Excel con ExcelJS (reemplaza a la libreria `xlsx@0.18.5`,
 * con vulnerabilidades conocidas y sin parches en npm).
 *
 * Reproduce la semantica que usaban las pantallas:
 *   - aoa_to_sheet  -> SheetSpec.rows (matriz de celdas)
 *   - json_to_sheet -> objectsToRows (encabezados = claves en orden de aparicion)
 *   - !cols / wch   -> columnWidths
 *   - !autofilter   -> autoFilter
 */

export type SheetCell = string | number | boolean | Date | null | undefined

export interface SheetSpec {
  name: string
  rows: SheetCell[][]
  /** Ancho por columna en caracteres (equivalente a `wch`). */
  columnWidths?: number[]
  /** Filtro automatico sobre todo el rango, como `!autofilter` = `!ref`. */
  autoFilter?: boolean
}

const XLSX_MIME = 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'

/** Equivalente a XLSX.utils.json_to_sheet: fila de encabezados + valores. */
export function objectsToRows(objects: Record<string, SheetCell>[]): SheetCell[][] {
  const headers: string[] = []

  for (const object of objects) {
    for (const key of Object.keys(object)) {
      if (!headers.includes(key)) {
        headers.push(key)
      }
    }
  }

  return [headers, ...objects.map(object => headers.map(header => object[header]))]
}

/** Nombre de hoja valido para Excel: sin []:*?/\ , maximo 31 caracteres, unico. */
export function sanitizeSheetName(name: string, used: Set<string>): string {
  const base = (name.replace(/[[\]:*?/\\]/g, ' ').trim() || 'Hoja').slice(0, 31)

  let candidate = base
  let counter = 2

  while (used.has(candidate.toLowerCase())) {
    const suffix = ` (${counter++})`
    candidate = base.slice(0, 31 - suffix.length) + suffix
  }

  used.add(candidate.toLowerCase())

  return candidate
}

function toExcelValue(cell: SheetCell): string | number | boolean | Date | null {
  return cell === undefined ? null : cell
}

export async function buildWorkbookBuffer(sheets: SheetSpec[]): Promise<ArrayBuffer> {
  const module = await import('exceljs')
  const ExcelJS = module.default ?? module

  const book = new ExcelJS.Workbook()
  book.creator = 'TitanMDM'
  book.created = new Date()

  const used = new Set<string>()

  for (const spec of sheets) {
    const sheet = book.addWorksheet(sanitizeSheetName(spec.name, used))

    for (const row of spec.rows) {
      sheet.addRow(row.map(toExcelValue))
    }

    spec.columnWidths?.forEach((width, index) => {
      sheet.getColumn(index + 1).width = width
    })

    const columns = Math.max(0, ...spec.rows.map(row => row.length))

    if (spec.autoFilter && columns > 0 && spec.rows.length > 0) {
      sheet.autoFilter = {
        from: { row: 1, column: 1 },
        to: { row: spec.rows.length, column: columns },
      }
    }
  }

  return (await book.xlsx.writeBuffer()) as ArrayBuffer
}

export async function downloadWorkbook(fileName: string, sheets: SheetSpec[]): Promise<void> {
  const buffer = await buildWorkbookBuffer(sheets)
  const url = URL.createObjectURL(new Blob([buffer], { type: XLSX_MIME }))

  const anchor = document.createElement('a')
  anchor.href = url
  anchor.download = fileName
  document.body.appendChild(anchor)
  anchor.click()
  anchor.remove()

  window.setTimeout(() => URL.revokeObjectURL(url), 1000)
}
