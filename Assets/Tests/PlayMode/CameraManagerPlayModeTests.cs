using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace SpearWander.PlayModeTests
{
    public class CameraManagerPlayModeTests
    {
        [Test]
        public void SelectionAppliesPrioritiesBoundsAndFixedAnchor()
        {
            GameObject explorationObject = null;
            GameObject corridorObject = null;
            GameObject horizontalObject = null;
            GameObject fixedObject = null;
            GameObject managerObject = null;
            GameObject roomObject = null;
            GameObject anchorObject = null;
            GameObject triggerObject = null;
            GameObject dialogueObject = null;

            try
            {
                Component exploration = CreateGameplayCamera(
                    "Exploration Camera", out explorationObject);
                Component corridor = CreateGameplayCamera(
                    "Vertical Corridor Camera", out corridorObject);
                Component horizontal = CreateGameplayCamera(
                    "Horizontal Corridor Camera", out horizontalObject);
                Component fixedCamera = CreateGameplayCamera(
                    "Fixed Camera", out fixedObject);

                Type managerType = ReflectionTestUtilities.ResolveRuntimeType("CameraManager");
                managerObject = new GameObject("Test Camera Manager");
                managerObject.SetActive(false);
                Component manager = managerObject.AddComponent(managerType);
                SetGameplayCameras(manager, exploration, corridor, horizontal, fixedCamera);
                ReflectionTestUtilities.SetInstanceField(
                    manager, "fixedAnchorTransitionDuration", 0f);
                managerObject.SetActive(true);

                Type settingsType =
                    ReflectionTestUtilities.ResolveRuntimeType("RoomCameraSettings");
                roomObject = new GameObject("Test Camera Bounds");
                roomObject.AddComponent<PolygonCollider2D>();
                Component settings = roomObject.AddComponent(settingsType);
                Type cameraType =
                    ReflectionTestUtilities.ResolveRuntimeType("RoomCameraType");
                ReflectionTestUtilities.SetInstanceField(
                    settings,
                    "cameraType",
                    Enum.Parse(cameraType, "Fixed"));

                anchorObject = new GameObject("Test Fixed Camera Anchor");
                anchorObject.transform.SetPositionAndRotation(
                    new Vector3(14f, -3f, -30f),
                    Quaternion.Euler(0f, 0f, 5f));
                ReflectionTestUtilities.SetInstanceField(
                    settings,
                    "fixedCameraAnchor",
                    anchorObject.transform);

                Type triggerType = ReflectionTestUtilities.ResolveRuntimeType("CameraSwitchTrigger");
                triggerObject = new GameObject("Test Fixed Camera Trigger");
                BoxCollider2D triggerCollider = triggerObject.AddComponent<BoxCollider2D>();
                triggerCollider.isTrigger = true;
                Component trigger = triggerObject.AddComponent(triggerType);
                ReflectionTestUtilities.SetInstanceField(
                    trigger, "cameraType", Enum.Parse(cameraType, "Fixed"));
                ReflectionTestUtilities.SetInstanceField(
                    trigger, "fixedCameraAnchor", anchorObject.transform);

                Type dialogueCameraType = FindLoadedType("Unity.Cinemachine.CinemachineCamera");
                dialogueObject = new GameObject("Independent Dialogue Camera");
                Component dialogueCamera = dialogueObject.AddComponent(dialogueCameraType);
                SetPriority(dialogueCamera, 20);

                Assert.That(
                    ReflectionTestUtilities.GetProperty(manager, "ActiveCameraType").ToString(),
                    Is.EqualTo("Exploration"),
                    "Exploration must be selected at startup.");
                AssertSelectedCameraPriority(
                    exploration, exploration, corridor, horizontal, fixedCamera);

                Assert.That(
                    ReflectionTestUtilities.InvokeInstance<bool>(
                        manager, "SelectCamera", Enum.Parse(cameraType, "VerticalCorridor")),
                    Is.True);
                Assert.That(
                    ReflectionTestUtilities.GetProperty(manager, "ActiveCameraType").ToString(),
                    Is.EqualTo("VerticalCorridor"));
                AssertSelectedCameraPriority(
                    corridor, exploration, corridor, horizontal, fixedCamera);

                Assert.That(
                    ReflectionTestUtilities.InvokeInstance<bool>(
                        manager, "SelectCamera", Enum.Parse(cameraType, "HorizontalCorridor")),
                    Is.True);
                Assert.That(
                    ReflectionTestUtilities.GetProperty(manager, "ActiveCameraType").ToString(),
                    Is.EqualTo("HorizontalCorridor"));
                AssertSelectedCameraPriority(
                    horizontal, exploration, corridor, horizontal, fixedCamera);

                Assert.That(
                    ReflectionTestUtilities.InvokeInstance<bool>(
                        manager, "SelectCamera", Enum.Parse(cameraType, "Fixed")),
                    Is.True);
                Assert.That(
                    ReflectionTestUtilities.GetProperty(manager, "ActiveCameraType").ToString(),
                    Is.EqualTo("Fixed"));
                AssertSelectedCameraPriority(
                    fixedCamera, exploration, corridor, horizontal, fixedCamera);

                Assert.That(
                    ReflectionTestUtilities.InvokeInstance<bool>(
                        manager,
                        "RegisterCameraSwitchTrigger",
                        trigger,
                        Enum.Parse(cameraType, "Fixed"),
                        anchorObject.transform),
                    Is.True);
                Assert.That(
                    ReflectionTestUtilities.GetProperty(manager, "ActiveCameraType").ToString(),
                    Is.EqualTo("Fixed"));
                Assert.That(
                    fixedObject.transform.position,
                    Is.EqualTo(anchorObject.transform.position));

                Assert.That(
                    ReflectionTestUtilities.InvokeInstance<bool>(
                        manager, "ApplyRoomSettings", settings),
                    Is.True);
                Assert.That(
                    ReflectionTestUtilities.GetProperty(manager, "ActiveCameraType").ToString(),
                    Is.EqualTo("Fixed"),
                    "An active switch trigger takes precedence over the Exploration fallback.");
                AssertSelectedCameraPriority(
                    fixedCamera, exploration, corridor, horizontal, fixedCamera);

                Assert.That(
                    fixedObject.transform.position,
                    Is.EqualTo(anchorObject.transform.position));
                Assert.That(
                    fixedObject.transform.rotation,
                    Is.EqualTo(anchorObject.transform.rotation));

                Collider2D expectedBounds = roomObject.GetComponent<Collider2D>();
                Assert.That(GetConfinerBounds(exploration), Is.SameAs(expectedBounds));
                Assert.That(GetConfinerBounds(corridor), Is.SameAs(expectedBounds));
                Assert.That(GetConfinerBounds(horizontal), Is.SameAs(expectedBounds));
                Assert.That(GetConfinerBounds(fixedCamera), Is.SameAs(expectedBounds));

                Vector3 fixedPosition = fixedObject.transform.position;
                ReflectionTestUtilities.InvokeInstance(
                    manager,
                    "ForceFollowingCameraPosition",
                    new Vector3(-50f, 100f, 0f));
                Assert.That(fixedObject.transform.position, Is.EqualTo(fixedPosition));

                Assert.That(GetPriority(dialogueCamera), Is.EqualTo(20),
                    "Gameplay camera selection must not modify Dialogue Camera priority.");

                ReflectionTestUtilities.InvokeInstance(
                    manager, "UnregisterCameraSwitchTrigger", trigger);

                Assert.That(
                    ReflectionTestUtilities.InvokeInstance<bool>(
                        manager, "SelectCamera", Enum.Parse(cameraType, "Exploration")),
                    Is.True);
                AssertSelectedCameraPriority(
                    exploration, exploration, corridor, horizontal, fixedCamera);
            }
            finally
            {
                DestroyIfAlive(dialogueObject);
                DestroyIfAlive(triggerObject);
                DestroyIfAlive(anchorObject);
                DestroyIfAlive(roomObject);
                DestroyIfAlive(managerObject);
                DestroyIfAlive(fixedObject);
                DestroyIfAlive(horizontalObject);
                DestroyIfAlive(corridorObject);
                DestroyIfAlive(explorationObject);
            }
        }

        private static void SetGameplayCameras(
            Component manager,
            Component exploration,
            Component verticalCorridor,
            Component horizontalCorridor,
            Component fixedCamera)
        {
            Type managerType = manager.GetType();
            Type slotType = managerType.GetNestedType("CameraSlot", BindingFlags.NonPublic);
            Assert.That(slotType, Is.Not.Null,
                "CameraManager must define a private CameraSlot type.");

            Type enumType = ReflectionTestUtilities.ResolveRuntimeType("RoomCameraType");
            Type listType = typeof(System.Collections.Generic.List<>).MakeGenericType(slotType);
            System.Collections.IList slots =
                (System.Collections.IList)Activator.CreateInstance(listType);

            AddCameraSlot(slots, slotType, enumType, "Exploration", exploration);
            AddCameraSlot(slots, slotType, enumType, "VerticalCorridor", verticalCorridor);
            AddCameraSlot(slots, slotType, enumType, "HorizontalCorridor", horizontalCorridor);
            AddCameraSlot(slots, slotType, enumType, "Fixed", fixedCamera);

            ReflectionTestUtilities.SetInstanceField(manager, "gameplayCameras", slots);
        }

        private static void AddCameraSlot(
            System.Collections.IList slots,
            Type slotType,
            Type enumType,
            string typeName,
            Component camera)
        {
            object slot = Activator.CreateInstance(slotType, nonPublic: true);
            slotType.GetField("type").SetValue(slot, Enum.Parse(enumType, typeName));
            slotType.GetField("camera").SetValue(slot, camera);
            slots.Add(slot);
        }

        private static Component CreateGameplayCamera(string name, out GameObject cameraObject)
        {
            cameraObject = new GameObject(name);
            Type cameraType = FindLoadedType("Unity.Cinemachine.CinemachineCamera");
            Component camera = cameraObject.AddComponent(cameraType);
            cameraObject.AddComponent(FindLoadedType(
                "Unity.Cinemachine.CinemachineConfiner2D"));
            return camera;
        }

        private static Collider2D GetConfinerBounds(Component camera)
        {
            Component confiner = camera.GetComponent(
                FindLoadedType("Unity.Cinemachine.CinemachineConfiner2D"));
            return ReflectionTestUtilities.GetInstanceField<Collider2D>(
                confiner, "BoundingShape2D");
        }

        private static int GetPriority(Component camera)
        {
            object priority = ReflectionTestUtilities.GetInstanceField(camera, "Priority");
            PropertyInfo value = priority.GetType().GetProperty("Value");
            return (int)value.GetValue(priority);
        }

        private static void SetPriority(Component camera, int value)
        {
            FieldInfo field = camera.GetType().GetField("Priority");
            object priority = field.GetValue(camera);
            PropertyInfo property = priority.GetType().GetProperty("Value");
            property.SetValue(priority, value);
            field.SetValue(camera, priority);
        }

        private static void AssertSelectedCameraPriority(
            Component selected,
            params Component[] cameras)
        {
            int selectedPriority = GetPriority(selected);
            int? inactivePriority = null;

            foreach (Component camera in cameras)
            {
                if (camera == selected)
                    continue;

                int priority = GetPriority(camera);
                inactivePriority ??= priority;
                Assert.That(priority, Is.EqualTo(inactivePriority.Value),
                    "All inactive gameplay cameras must share one priority.");
            }

            Assert.That(inactivePriority.HasValue, Is.True,
                "At least one inactive gameplay camera is required.");
            Assert.That(selectedPriority, Is.GreaterThan(inactivePriority.Value),
                "The selected gameplay camera must outrank every inactive camera.");
        }

        private static Type FindLoadedType(string fullName)
        {
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Type type = assemblies[i].GetType(fullName, false);
                if (type != null)
                    return type;
            }

            throw new AssertionException($"Type '{fullName}' is not loaded.");
        }

        private static void DestroyIfAlive(GameObject gameObject)
        {
            if (gameObject != null)
                UnityEngine.Object.DestroyImmediate(gameObject);
        }
    }
}
