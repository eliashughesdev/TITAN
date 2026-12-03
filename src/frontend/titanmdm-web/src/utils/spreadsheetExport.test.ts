import ExcelJS from 'exceljs'
import { afterEach, describe, expect, it, vi } from 'vitest'

import {
  buildWorkbookBuffer,
  downloadWorkbook,
  objectsToRows,
  sanitizeSheetName,
} from './spreadsheetExport'

async function readBack(buffer: ArrayBuffer) {
  const book = new ExcelJS.Workbook()
  await book.xlsx.load(buffer)
  return book
}

describe('objectsToRows (equivalente a json_to_sheet)', () => {
  it('usa las claves como encabezados en orden de aparición', () => {
    expect(
      objectsToRows([
        { Codigo: '001', Nombre: 'Ana', Total: 8.5 },
        { Codigo: 'TOTAL', Nombre: '-', Total: 8.5 },
      ]),
    ).toEqual([
      ['Codigo', 'Nombre', 'Total'],
      ['001', 'Ana', 8.5],
      ['TOTAL', '-', 8.5],
    ])
  })

  it('agrega claves nuevas al final y deja vacías las que faltan', () => {
    expect(objectsToRows([{ a: 1 }, { b: 2 }])).toEqual([
      ['a', 'b'],
      [1, undefined],
      [undefined, 2],
    ])
  })
})

describe('sanitizeSheetName', () => {
  it('limita a 31 caracteres y elimina caracteres inválidos', () => {
    const name = sanitizeSheetName('Sistemas/Operativos: [Windows] y Android*?', new Set())

    expect(name.length).toBeLessThanOrEqual(31)
    expect(name).not.toMatch(/[[\]:*?/\\]/)
  })

  it('evita nombres duplicados', () => {
    const used = new Set<string>()

    expect(sanitizeSheetName('Datos', used)).toBe('Datos')
    expect(sanitizeSheetName('datos', used)).toBe('datos (2)')
  })

  it('conserva nombres válidos tal cual', () => {
    expect(sanitizeSheetName('Información', new Set())).toBe('Información')
  })
})

describe('buildWorkbookBuffer', () => {
  it('genera un .xlsx con las hojas, celdas, anchos y filtro esperados', async () => {
    const buffer = await buildWorkbookBuffer([
      {
        name: 'Dispositivos',
        rows: [
          ['Nombre', 'Administrado', 'Horas'],
          ['PC-01', 'Sí', 12.5],
          ['PC-02', 'No', null],
        ],
        columnWidths: [24, 24, 24],
        autoFilter: true,
      },
      {
        name: 'Filtros',
        rows: [
          ['search', 'ñandú'],
          ['registros', 2],
        ],
      },
    ])

    const book = await readBack(buffer)

    expect(book.worksheets.map(sheet => sheet.name)).toEqual(['Dispositivos', 'Filtros'])

    const devices = book.getWorksheet('Dispositivos')!
    expect(devices.getCell('A1').value).toBe('Nombre')
    expect(devices.getCell('B2').value).toBe('Sí')
    expect(devices.getCell('C2').value).toBe(12.5)
    expect(devices.getCell('C3').value).toBeNull()
    expect(devices.getColumn(1).width).toBe(24)
    expect(devices.autoFilter).toBeTruthy()

    const filters = book.getWorksheet('Filtros')!
    expect(filters.getCell('B1').value).toBe('ñandú')
    expect(filters.getCell('B2').value).toBe(2)
  })
})

describe('downloadWorkbook', () => {
  afterEach(() => {
    vi.restoreAllMocks()
  })

  it('descarga el archivo con el nombre indicado', async () => {
    const createObjectURL = vi.fn(() => 'blob:titan')
    Object.defineProperty(URL, 'createObjectURL', { configurable: true, value: createObjectURL })
    Object.defineProperty(URL, 'revokeObjectURL', { configurable: true, value: vi.fn() })

    const click = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => undefined)

    await downloadWorkbook('reporte.xlsx', [{ name: 'Hoja', rows: [['a']] }])

    expect(createObjectURL).toHaveBeenCalledTimes(1)
    expect(click).toHaveBeenCalledTimes(1)

    const anchor = click.mock.instances[0] as unknown as HTMLAnchorElement
    expect(anchor.download).toBe('reporte.xlsx')
  })
})
