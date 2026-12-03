import { useEffect } from 'react'
import { useThree } from '@react-three/fiber'
import * as THREE from 'three'
import { RoomEnvironment } from 'three/examples/jsm/environments/RoomEnvironment.js'

/** Reflejos de estudio para el metal (sin archivos HDR externos). */
function applyStudioEnvironment(
  gl: THREE.WebGLRenderer,
  scene: THREE.Scene,
): () => void {
  const pmrem = new THREE.PMREMGenerator(gl)
  const room = new RoomEnvironment()
  const texture = pmrem.fromScene(room, 0.04).texture

  scene.environment = texture

  return () => {
    scene.environment = null
    texture.dispose()
    room.dispose()
    pmrem.dispose()
  }
}

function SceneEnvironment() {
  const gl = useThree(state => state.gl)
  const scene = useThree(state => state.scene)

  useEffect(() => applyStudioEnvironment(gl, scene), [gl, scene])

  return null
}

/** Iluminación común del Titan 3D (login y asistente de la consola). */
export function TitanSceneLighting() {
  return (
    <>
      <SceneEnvironment />
      <hemisphereLight args={['#dfe8ff', '#0b1a44', 0.7]} />
      <directionalLight position={[-4, 6, 8]} intensity={2.1} color="#ffffff" />
      <directionalLight position={[5, 2, -6]} intensity={2.4} color="#6f9bff" />
      <pointLight position={[0, -3, 6]} intensity={6} distance={20} color="#5cc8ff" />
    </>
  )
}
