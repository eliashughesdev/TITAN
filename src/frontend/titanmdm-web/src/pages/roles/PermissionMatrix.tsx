import {
  ChevronDown,
  ChevronsDownUp,
  ChevronsUpDown,
  Search,
} from 'lucide-react'

import {
  useEffect,
  useMemo,
  useRef,
  useState,
} from 'react'

import type {
  PermissionAction,
  PermissionModule,
  PermissionResource,
} from '../../api/rolesApi'

import {
  ACTION_LABELS,
  MATRIX_ACTIONS,
  actionId,
  countSelected,
  matchesFilter,
  moduleIds,
  selectionState,
  toggleModule,
  toggleResourceAction,
  type SelectionState,
} from './permissionMatrixLogic'

import './PermissionMatrix.css'

interface PermissionMatrixProps {
  modules: PermissionModule[]
  selected: ReadonlySet<string>
  readOnly: boolean
  onChange: (next: Set<string>) => void
}

/*
 * Matriz jerárquica de permisos:
 *   Nivel 1 → módulo (acordeón con selector maestro).
 *   Nivel 2 → pantalla / recurso con columnas Ver · Editar · Borrar.
 */
export function PermissionMatrix({
  modules,
  selected,
  readOnly,
  onChange,
}: PermissionMatrixProps) {
  const [expanded, setExpanded] = useState<ReadonlySet<string>>(
    () => new Set(),
  )

  const [filter, setFilter] = useState('')

  const visible = useMemo(
    () =>
      modules
        .map(module => ({
          module,
          resources: module.resources.filter(resource =>
            matchesFilter(resource, module, filter),
          ),
        }))
        .filter(entry => entry.resources.length > 0),
    [modules, filter],
  )

  const isFiltering = filter.trim().length > 0

  const allExpanded =
    visible.length > 0 &&
    visible.every(entry => expanded.has(entry.module.module))

  const toggleExpanded = (code: string) => {
    setExpanded(current => {
      const next = new Set(current)

      if (next.has(code)) {
        next.delete(code)
      } else {
        next.add(code)
      }

      return next
    })
  }

  const setAllExpanded = (open: boolean) => {
    setExpanded(
      open
        ? new Set(visible.map(entry => entry.module.module))
        : new Set(),
    )
  }

  return (
    <div className="permission-matrix">
      <div className="permission-matrix__toolbar">
        <label className="permission-matrix__search">
          <Search size={14} aria-hidden="true" />

          <input
            type="search"
            value={filter}
            placeholder="Buscar pantalla o permiso"
            aria-label="Buscar pantalla o permiso"
            onChange={event => setFilter(event.target.value)}
          />
        </label>

        <button
          type="button"
          className="permission-matrix__expand"
          onClick={() => setAllExpanded(!allExpanded)}
        >
          {allExpanded ? (
            <ChevronsDownUp size={14} aria-hidden="true" />
          ) : (
            <ChevronsUpDown size={14} aria-hidden="true" />
          )}

          {allExpanded ? 'Contraer todo' : 'Expandir todo'}
        </button>
      </div>

      {visible.length === 0 && (
        <p className="permission-matrix__empty">
          Ninguna pantalla coincide con la búsqueda.
        </p>
      )}

      {visible.map(({ module, resources }) => {
        const ids = moduleIds(module)
        const state = selectionState(selected, ids)
        const open = isFiltering || expanded.has(module.module)
        const bodyId = `permission-module-${module.module}`

        return (
          <section
            key={module.module}
            className={
              'permission-module' +
              (open ? ' permission-module--open' : '')
            }
          >
            <header className="permission-module__header">
              <MasterCheckbox
                state={state}
                disabled={readOnly}
                label={`Seleccionar todo ${module.name}`}
                onChange={checked =>
                  onChange(toggleModule(selected, module, checked))
                }
              />

              <button
                type="button"
                className="permission-module__toggle"
                aria-expanded={open}
                aria-controls={bodyId}
                onClick={() => toggleExpanded(module.module)}
              >
                <span className="permission-module__title">
                  <strong>{module.name}</strong>
                  <small>{module.description}</small>
                </span>

                <span
                  className={
                    'permission-module__count' +
                    (state === 'none' ? '' : ' permission-module__count--active')
                  }
                >
                  {countSelected(selected, module)}/{ids.length}
                </span>

                <ChevronDown
                  size={16}
                  aria-hidden="true"
                  className="permission-module__chevron"
                />
              </button>
            </header>

            {open && (
              <div id={bodyId} className="permission-module__body">
                <table className="permission-table">
                  <thead>
                    <tr>
                      <th scope="col">Pantalla / funcionalidad</th>

                      {MATRIX_ACTIONS.map(action => (
                        <th key={action} scope="col" className="permission-table__action">
                          {ACTION_LABELS[action]}
                        </th>
                      ))}
                    </tr>
                  </thead>

                  <tbody>
                    {resources.map(resource => (
                      <ResourceRow
                        key={resource.resource}
                        resource={resource}
                        selected={selected}
                        readOnly={readOnly}
                        onToggle={(action, checked) =>
                          onChange(
                            toggleResourceAction(selected, resource, action, checked),
                          )
                        }
                      />
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </section>
        )
      })}
    </div>
  )
}

interface ResourceRowProps {
  resource: PermissionResource
  selected: ReadonlySet<string>
  readOnly: boolean
  onToggle: (action: PermissionAction, checked: boolean) => void
}

function ResourceRow({
  resource,
  selected,
  readOnly,
  onToggle,
}: ResourceRowProps) {
  return (
    <tr>
      <th scope="row" className="permission-table__resource">
        <strong>{resource.name}</strong>
        <span>{resource.description}</span>
      </th>

      {MATRIX_ACTIONS.map(action => {
        const id = actionId(resource, action)
        const item = resource.actions.find(entry => entry.action === action)

        if (!id || !item) {
          return (
            <td key={action} className="permission-table__action">
              <input
                type="checkbox"
                disabled
                aria-label={`${ACTION_LABELS[action]} no aplica para ${resource.name}`}
                title="No aplica para esta pantalla"
                className="permission-table__na"
              />
            </td>
          )
        }

        return (
          <td key={action} className="permission-table__action">
            <input
              type="checkbox"
              checked={selected.has(id)}
              disabled={readOnly}
              aria-label={`${ACTION_LABELS[action]}: ${resource.name}`}
              title={`${item.description}\n${item.code}`}
              onChange={event => onToggle(action, event.target.checked)}
            />
          </td>
        )
      })}
    </tr>
  )
}

interface MasterCheckboxProps {
  state: SelectionState
  disabled: boolean
  label: string
  onChange: (checked: boolean) => void
}

function MasterCheckbox({
  state,
  disabled,
  label,
  onChange,
}: MasterCheckboxProps) {
  const ref = useRef<HTMLInputElement>(null)

  useEffect(() => {
    if (ref.current) {
      ref.current.indeterminate = state === 'some'
    }
  }, [state])

  return (
    <input
      ref={ref}
      type="checkbox"
      className="permission-module__master"
      checked={state === 'all'}
      disabled={disabled}
      aria-label={label}
      aria-checked={state === 'some' ? 'mixed' : state === 'all'}
      onChange={() => onChange(state !== 'all')}
    />
  )
}
