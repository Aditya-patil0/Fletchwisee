import { useState } from 'react'
import { fireEvent, render, screen } from '@testing-library/react'
import { describe, expect, it, vi } from 'vitest'
import { setProfileLimits } from '../data/limits'
import { SkillsCompaniesStep, type SkillsCompaniesData } from './SkillsCompaniesStep'

const VALID: SkillsCompaniesData = {
  skills: ['React', 'Go', 'SQL'],
  experience: '1–3 yrs',
  companyTypes: ['startup', 'product'],
  dreamCompanies: [],
  qualification: 'MCA',
  resume: null,
}

// The step's data lives in its parent, so the tests need a small stateful one.
function Harness({ initial, onNext }: { initial: SkillsCompaniesData; onNext: () => void }) {
  const [data, setData] = useState(initial)
  return <SkillsCompaniesStep data={data} onChange={setData} onBack={() => {}} onNext={onNext} />
}

function setup(changes: Partial<SkillsCompaniesData> = {}) {
  const onNext = vi.fn()
  render(<Harness initial={{ ...VALID, ...changes }} onNext={onNext} />)
  return onNext
}

const next = () => fireEvent.click(screen.getByRole('button', { name: 'Next' }))

function chooseResume(name: string, sizeBytes = 1024) {
  const file = new File(['x'], name)
  Object.defineProperty(file, 'size', { value: sizeBytes })
  fireEvent.change(screen.getByLabelText('Resume'), { target: { files: [file] } })
}

describe('SkillsCompaniesStep', () => {
  it('continues with valid answers, without a resume or dream companies', () => {
    const onNext = setup()
    next()
    expect(onNext).toHaveBeenCalledWith(VALID)
  })

  it('shows an error for each missing answer', () => {
    const onNext = setup({ skills: ['React', 'Go'], experience: '', companyTypes: ['gcc'], qualification: '' })
    next()
    expect(screen.getByText(/add at least 3 top skills/i)).toBeInTheDocument()
    expect(screen.getByText('Select an experience range or enter exact years.')).toBeInTheDocument()
    expect(screen.getByText('Pick at least 2 company types.')).toBeInTheDocument()
    expect(screen.getByText('Select your highest qualification.')).toBeInTheDocument()
    expect(onNext).not.toHaveBeenCalled()
  })

  it('adds a typed skill, and ignores one already added', () => {
    const onNext = setup()
    const input = screen.getByLabelText(/top skills/i)
    for (const value of ['Elixir', 'react']) {
      fireEvent.change(input, { target: { value } })
      fireEvent.keyDown(input, { key: 'Enter' })
    }
    next()
    expect(onNext).toHaveBeenCalledWith({ ...VALID, skills: ['React', 'Go', 'SQL', 'Elixir'] })
  })

  it('keeps a skill and a company that were typed without pressing Enter', () => {
    const onNext = setup({ skills: ['React', 'Go'] })
    fireEvent.change(screen.getByLabelText(/top skills/i), { target: { value: 'Elixir, react' } })
    fireEvent.change(screen.getByLabelText('Dream companies'), { target: { value: ' Zoho ' } })
    next()
    expect(onNext).toHaveBeenCalledWith({
      ...VALID,
      skills: ['React', 'Go', 'Elixir'],
      dreamCompanies: ['Zoho'],
    })
    expect(screen.getByLabelText(/top skills/i)).toHaveValue('')
    expect(screen.getByRole('button', { name: 'Remove Elixir' })).toBeInTheDocument()
  })

  it('hides the skill box at six skills', () => {
    setup({ skills: ['A', 'B', 'C', 'D', 'E', 'F'] })
    expect(screen.queryByLabelText(/top skills/i)).not.toBeInTheDocument()
    fireEvent.click(screen.getByRole('button', { name: 'Remove F' }))
    expect(screen.getByLabelText(/top skills/i)).toBeInTheDocument()
  })

  it('follows the limits the admins set for skills and dream companies', () => {
    setProfileLimits({ skillsMin: 2, skillsMax: 3, locationsMax: 2, dreamCompaniesMax: 2 })
    setup({ dreamCompanies: ['Google', 'Uber'] })
    expect(screen.getByText('Top skills (2–3)')).toBeInTheDocument()
    expect(screen.getByText('3/3')).toBeInTheDocument()
    expect(screen.getByText('2/2')).toBeInTheDocument()
    // Both lists are full, so neither shows its search box.
    expect(screen.queryByLabelText(/top skills/i)).not.toBeInTheDocument()
    expect(screen.queryByLabelText('Dream companies')).not.toBeInTheDocument()
    fireEvent.click(screen.getByRole('button', { name: 'Remove Uber' }))
    expect(screen.getByLabelText('Dream companies')).toBeInTheDocument()
  })

  it('asks for as many skills as the admins require', () => {
    setProfileLimits({ skillsMin: 4, skillsMax: 6, locationsMax: 2, dreamCompaniesMax: 20 })
    const onNext = setup()
    next()
    expect(screen.getByText('Add at least 4 top skills.')).toBeInTheDocument()
    expect(onNext).not.toHaveBeenCalled()
  })

  it('takes more than eight dream companies, up to the default of twenty', () => {
    setup({ dreamCompanies: Array.from({ length: 19 }, (_, i) => `Company ${i + 1}`) })
    const input = screen.getByLabelText('Dream companies')
    fireEvent.change(input, { target: { value: 'Company 20' } })
    fireEvent.keyDown(input, { key: 'Enter' })
    expect(screen.getByText('20/20')).toBeInTheDocument()
    expect(screen.queryByLabelText('Dream companies')).not.toBeInTheDocument()
  })

  it('accepts exact years, and clears them when a range is chosen', () => {
    const onNext = setup()
    const years = screen.getByLabelText('Custom exact years of experience')
    fireEvent.change(years, { target: { value: '4.5' } })
    next()
    expect(onNext).toHaveBeenLastCalledWith({ ...VALID, experience: '4.5 yrs' })

    fireEvent.click(screen.getByRole('radio', { name: 'Fresher' }))
    expect(years).toHaveValue('')
    next()
    expect(onNext).toHaveBeenLastCalledWith({ ...VALID, experience: 'Fresher' })
  })

  it('caps exact years at 50', () => {
    setup()
    const years = screen.getByLabelText('Custom exact years of experience')
    fireEvent.change(years, { target: { value: '99' } })
    expect(years).toHaveValue('50')
  })

  it('asks for a resume only when it is switched on', () => {
    setup()
    expect(screen.queryByText(/resume/i)).not.toBeInTheDocument()
  })

  it('accepts a PDF resume, and can remove it', () => {
    vi.stubEnv('VITE_RESUME_ENABLED', 'true')
    setup()
    chooseResume('cv.pdf')
    expect(screen.getByText('cv.pdf')).toBeInTheDocument()
    fireEvent.click(screen.getByRole('button', { name: 'Remove resume' }))
    expect(screen.queryByText('cv.pdf')).not.toBeInTheDocument()
  })

  it('rejects a resume of the wrong type or over 5 MB', () => {
    vi.stubEnv('VITE_RESUME_ENABLED', 'true')
    setup()
    chooseResume('cv.exe')
    expect(screen.getByText('Upload a PDF, DOC, or DOCX file.')).toBeInTheDocument()
    chooseResume('cv.pdf', 5 * 1024 * 1024 + 1)
    expect(screen.getByText('File must be under 5 MB.')).toBeInTheDocument()
  })
})
