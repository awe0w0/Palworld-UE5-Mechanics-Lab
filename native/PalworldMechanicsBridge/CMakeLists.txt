cmake_minimum_required(VERSION 3.20)
project(PalworldMechanicsBridge LANGUAGES CXX)

add_library(PalworldMechanicsBridge SHARED bridge.cpp)
target_compile_features(PalworldMechanicsBridge PRIVATE cxx_std_20)
target_compile_definitions(PalworldMechanicsBridge PRIVATE WIN32_LEAN_AND_MEAN NOMINMAX UNICODE _UNICODE)
target_compile_options(PalworldMechanicsBridge PRIVATE /W4 /permissive- /EHsc)
set_target_properties(PalworldMechanicsBridge PROPERTIES
    OUTPUT_NAME "PalworldMechanicsBridge"
    RUNTIME_OUTPUT_DIRECTORY "${CMAKE_CURRENT_SOURCE_DIR}/bin/$<CONFIG>"
)
