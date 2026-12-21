import { Workbook, ValueType } from 'exceljs'
import type { CatalogEntry } from './api'

export type Entry = { studentNumber: string; displayName: string; email: string; departmentId: string; departmentName: string }
type ImportEntry = Pick<Entry, 'studentNumber' | 'displayName' | 'email' | 'departmentId'>

const headers = ['Student ID', 'Name', 'Email', 'Department']

export async function downloadTemplate(departments: CatalogEntry[]) {
  const workbook = new Workbook()
  const roster = workbook.addWorksheet('Students')
  roster.addRow(headers)
  roster.getColumn(1).numFmt = '@'
  const units = workbook.addWorksheet('Departments')
  units.addRow(['Department'])
  departments.forEach((unit) => units.addRow([unit.name]))
  await downloadWorkbook(workbook, 'CGMS-students.xlsx')
}

export async function downloadRoster(students: Entry[]) {
  const workbook = new Workbook()
  const sheet = workbook.addWorksheet('Students')
  sheet.addRow(headers)
  for (const student of students) {
    sheet.addRow([student.studentNumber, student.displayName, student.email, student.departmentName])
  }
  sheet.autoFilter = 'A1:D1'
  sheet.getColumn(1).width = 18
  sheet.getColumn(1).numFmt = '@'
  await downloadWorkbook(workbook, 'CGMS-student-roster.xlsx')
}

async function downloadWorkbook(workbook: Workbook, filename: string) {
  for (const sheet of workbook.worksheets) {
    sheet.columns.forEach((column) => { if (!column.width) column.width = 42 })
    sheet.getRow(1).font = { bold: true, color: { argb: 'FFFFFFFF' } }
    sheet.getRow(1).fill = { type: 'pattern', pattern: 'solid', fgColor: { argb: 'FF174782' } }
    sheet.views = [{ state: 'frozen', ySplit: 1 }]
  }
  const url = URL.createObjectURL(new Blob([await workbook.xlsx.writeBuffer()]))
  const link = document.createElement('a')
  link.download = filename
  link.href = url
  link.click()
  setTimeout(() => URL.revokeObjectURL(url), 1000)
}

export async function readRoster(file: File, departments: CatalogEntry[]) {
  if (!file.name.toLowerCase().endsWith('.xlsx') || file.size > 5 * 1024 * 1024)
    throw new Error('Choose an .xlsx workbook up to 5 MB.')
  const workbook = new Workbook()
  try {
    await workbook.xlsx.load(await file.arrayBuffer())
  } catch {
    throw new Error('Could not read this workbook. Save it as an unprotected .xlsx file.')
  }
  const sheet = workbook.worksheets[0]
  if (!sheet) throw new Error('The workbook has no worksheets.')
  const columns = new Map<string, number>()
  sheet.getRow(1).eachCell((cell, index) => {
    const label = cell.text.trim().toLowerCase()
    if (columns.has(label)) throw new Error('Duplicate column in row 1: ' + label)
    columns.set(label, index)
  })
  const indexes = headers.map((header) => {
    const index = columns.get(header.toLowerCase())
    if (!index) throw new Error('Missing column in row 1: ' + header)
    return index
  })
  const units = new Map(departments.map((unit) => [unit.name.trim().toLowerCase(), unit.id]))
  const rows: ImportEntry[] = []
  const emails = new Set<string>()
  const studentNumbers = new Set<string>()
  sheet.eachRow((row, number) => {
    if (number === 1) return
    const [studentNumber, displayName, email, department] = indexes.map((index, field) => {
      const cell = row.getCell(index)
      if (cell.type === ValueType.Formula) throw new Error('Row ' + number + ' needs plain values.')
      if (field === 0 && cell.value !== null) {
        if (typeof cell.value === 'number' && Number.isSafeInteger(cell.value) && cell.value >= 0) {
          const length = /^0{1,64}$/.test(cell.numFmt ?? '') ? cell.numFmt.length : 0
          return String(cell.value).padStart(length, '0')
        }
        if (typeof cell.value !== 'string') throw new Error('Enter the Student ID as text on row ' + number + '.')
      }
      return cell.text.trim()
    })
    if (!studentNumber && !displayName && !email && !department) return
    if (!studentNumber || studentNumber.length > 64) throw new Error('Row ' + number + ' needs a Student ID of up to 64 characters.')
    if (!displayName || !email) throw new Error('Row ' + number + ' needs a name and email.')
    const departmentId = units.get(department.toLowerCase())
    if (!departmentId) throw new Error('Row ' + number + ' needs an existing department name.')
    if (emails.has(email.toLowerCase())) throw new Error('Duplicate email on row ' + number + '.')
    if (studentNumbers.has(studentNumber)) throw new Error('Duplicate Student ID on row ' + number + '.')
    emails.add(email.toLowerCase())
    studentNumbers.add(studentNumber)
    rows.push({ studentNumber, displayName, email, departmentId })
  })
  if (!rows.length || rows.length > 9000) throw new Error('Enter 1 to 9,000 students on the first sheet.')
  return rows
}
